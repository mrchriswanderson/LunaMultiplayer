//=====================================================================================\
// Project: LunaMultiplayer (fork)
//    Repo: LunaMultiplayer
//    File: LmpRustRunner/src/control.rs
// Version: 0.2.0
// Changed: 2026-12-04 07:42:56 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   The control socket: how `lmp-runner send|status|restart|stop|allow-part` reach a
//   running lmp-runner. A Unix socket, DATA/runner/control.sock by default, in a
//   folder only its owner can open (0700), the socket itself 0600. Each connection is
//   checked: the caller must be the same user as the runner (or root), else it is
//   refused.
//   The protocol is one line each way. Requests: "send <console line>", "status",
//   "restart", "stop", "allow-part [--no-restart] <part name>...". Replies start
//   "ok" or "error:". A request is at most 1024 bytes of UTF-8 with no control
//   characters, read within 5 seconds; the reply comes within 10 (allow-part waits
//   up to 6 for the server to say who is online). Part names are checked here too
//   (modcontrol.rs), whatever the client checked.
//   A socket that answers means a runner is already looking after this data folder:
//   bind() refuses to start a second one, so two servers never share one universe.
//   FORK: lmp-cs05 -- CustomCodeDoc/change-sets/lmp-cs05-rust-runner.md
//   FORK: lmp-cs08 -- CustomCodeDoc/change-sets/lmp-cs08-allow-part.md
//-------------------------------------------------------------------------------------/
use std::fs;
use std::io::{self, BufRead, BufReader, Read, Write};
use std::os::unix::fs::{DirBuilderExt, PermissionsExt};
use std::os::unix::io::AsRawFd;
use std::os::unix::net::{UnixListener, UnixStream};
use std::path::Path;
use std::sync::mpsc::{self, Sender};
use std::thread;
use std::time::Duration;

use crate::modcontrol;
use crate::supervisor::{log, Event};
use crate::unix;

/// The longest request line accepted, in bytes.
const MAX_LINE: usize = 1024;

/// What a client asked the runner to do.
#[derive(Debug, PartialEq, Eq)]
pub enum Request {
    Send(String),
    Status,
    Restart,
    Stop,
    /// Part names to allow (checked, each once), and whether to restart when nobody is online.
    AllowPart {
        names: Vec<String>,
        restart: bool,
    },
}

/// Reads one request line.
pub fn parse_request(line: &str) -> Result<Request, String> {
    let line = line.trim_end_matches(['\r', '\n']);
    if line.chars().any(|c| c.is_control() && c != '\t') {
        return Err("control characters are not allowed".into());
    }
    let (verb, rest) = line.split_once(' ').unwrap_or((line, ""));
    match verb {
        "send" if rest.trim().is_empty() => Err("send needs a console line".into()),
        "send" => Ok(Request::Send(rest.to_string())),
        "status" | "restart" | "stop" if !rest.is_empty() => {
            Err(format!("{verb} takes nothing more"))
        }
        "status" => Ok(Request::Status),
        "restart" => Ok(Request::Restart),
        "stop" => Ok(Request::Stop),
        "allow-part" => {
            let mut words: Vec<&str> = rest.split_whitespace().collect();
            let restart = words.first() != Some(&"--no-restart");
            if !restart {
                words.remove(0);
            }
            let names = modcontrol::check_part_names(&words)?;
            Ok(Request::AllowPart { names, restart })
        }
        _ => Err(format!("unknown request '{verb}'")),
    }
}

/// Makes the socket, refusing if another runner answers on it, and returns its listener.
pub fn bind(socket: &Path) -> io::Result<UnixListener> {
    if let Some(dir) = socket.parent().filter(|d| !d.as_os_str().is_empty()) {
        if !dir.exists() {
            fs::DirBuilder::new()
                .recursive(true)
                .mode(0o700)
                .create(dir)?;
        } else if fs::metadata(dir)?.permissions().mode() & 0o077 != 0 {
            log(&format!(
                "warning: {} can be opened by other users; the socket's own 0600 and the caller \
                 check still apply",
                dir.display()
            ));
        }
    }
    if socket.exists() {
        if UnixStream::connect(socket).is_ok() {
            return Err(io::Error::new(
                io::ErrorKind::AddrInUse,
                format!("another lmp-runner is answering on {}", socket.display()),
            ));
        }
        fs::remove_file(socket)?;
    }
    let listener = UnixListener::bind(socket).map_err(|e| {
        io::Error::new(
            e.kind(),
            format!(
                "cannot make the socket {} ({e}; the path must be under 104 bytes)",
                socket.display()
            ),
        )
    })?;
    fs::set_permissions(socket, fs::Permissions::from_mode(0o600))?;
    Ok(listener)
}

/// Answers connections until the runner ends; each request goes to the supervisor as an Event.
pub fn serve(listener: UnixListener, events: Sender<Event>) {
    thread::spawn(move || {
        for connection in listener.incoming() {
            match connection {
                Ok(stream) => {
                    let events = events.clone();
                    thread::spawn(move || answer(stream, events));
                }
                Err(e) => log(&format!("control socket: {e}")),
            }
        }
    });
}

/// Reads one request from a connection, hands it to the supervisor and writes the reply.
fn answer(mut stream: UnixStream, events: Sender<Event>) {
    let me = unix::effective_uid();
    match unix::peer_uid(stream.as_raw_fd()) {
        Ok(uid) if uid == me || uid == 0 => {}
        Ok(uid) => {
            log(&format!(
                "control socket: refused a caller with user id {uid}"
            ));
            let _ = writeln!(stream, "error: refused");
            return;
        }
        Err(e) => {
            let _ = writeln!(stream, "error: cannot check the caller ({e})");
            return;
        }
    }
    let _ = stream.set_read_timeout(Some(Duration::from_secs(5)));
    let _ = stream.set_write_timeout(Some(Duration::from_secs(5)));

    let mut raw = Vec::new();
    let read = BufReader::new((&stream).take(MAX_LINE as u64 + 1)).read_until(b'\n', &mut raw);
    let reply = match read {
        Err(e) => format!("error: {e}"),
        Ok(_) if raw.len() > MAX_LINE => format!("error: longer than {MAX_LINE} bytes"),
        Ok(_) => match String::from_utf8(raw)
            .map_err(|_| "not UTF-8".to_string())
            .and_then(|t| parse_request(&t))
        {
            Err(e) => format!("error: {e}"),
            Ok(request) => {
                let (reply_to, reply) = mpsc::channel();
                if events.send(Event::Control(request, reply_to)).is_err() {
                    "error: the runner is closing".to_string()
                } else {
                    reply
                        .recv_timeout(Duration::from_secs(10))
                        .unwrap_or_else(|_| "error: no answer".into())
                }
            }
        },
    };
    let _ = writeln!(stream, "{reply}");
}

/// Sends one request to a running lmp-runner, prints its reply and returns the exit status.
pub fn client(socket: &Path, request: &str) -> i32 {
    match ask(socket, request) {
        Ok(reply) => {
            println!("{reply}");
            if reply.starts_with("ok") {
                0
            } else {
                1
            }
        }
        Err(e)
            if matches!(
                e.kind(),
                io::ErrorKind::NotFound | io::ErrorKind::ConnectionRefused
            ) =>
        {
            eprintln!(
                "error: no lmp-runner is answering on {} (is it running?)",
                socket.display()
            );
            1
        }
        Err(e) => {
            eprintln!("error: {} ({e})", socket.display());
            1
        }
    }
}

/// Writes a request line and reads the one-line reply.
fn ask(socket: &Path, request: &str) -> io::Result<String> {
    let mut stream = UnixStream::connect(socket)?;
    stream.set_read_timeout(Some(Duration::from_secs(20)))?;
    writeln!(stream, "{request}")?;
    let mut reply = String::new();
    BufReader::new(stream).read_line(&mut reply)?;
    if reply.is_empty() {
        return Err(io::Error::new(io::ErrorKind::UnexpectedEof, "no reply"));
    }
    Ok(reply.trim_end().to_string())
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn requests() {
        assert_eq!(parse_request("status\n"), Ok(Request::Status));
        assert_eq!(parse_request("restart"), Ok(Request::Restart));
        assert_eq!(parse_request("stop\r\n"), Ok(Request::Stop));
        assert_eq!(
            parse_request("send /say hi there"),
            Ok(Request::Send("/say hi there".into()))
        );
        assert!(parse_request("send ").is_err());
        assert!(parse_request("status now").is_err());
        assert!(parse_request("send /say \u{1b}[31m").is_err());
        assert!(parse_request("reboot").is_err());
        assert_eq!(
            parse_request("allow-part a.v2 b a.v2\n"),
            Ok(Request::AllowPart {
                names: vec!["a.v2".into(), "b".into()],
                restart: true
            })
        );
        assert_eq!(
            parse_request("allow-part --no-restart a"),
            Ok(Request::AllowPart {
                names: vec!["a".into()],
                restart: false
            })
        );
        assert!(parse_request("allow-part").is_err());
        assert!(parse_request("allow-part --no-restart").is_err());
        assert!(parse_request("allow-part a </string>").is_err());
        assert!(parse_request("allow-part --restart a").is_err());
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-04 - 0.1.0: First version (Chris: "Can you make a cs for a rust runner and
//              we will work on the OSX version for now").
// 2026-12-04 - 0.2.0: The allow-part request, lmp-cs08 (Chris: "Operator-only (docker
//              exec / the runner's local socket)").
//-------------------------------------------------------------------------------------/
