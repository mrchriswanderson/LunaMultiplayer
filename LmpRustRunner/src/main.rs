//=====================================================================================\
// Project: LunaMultiplayer (fork)
//    Repo: LunaMultiplayer
//    File: LmpRustRunner/src/main.rs
// Version: 0.2.0
// Changed: 2026-12-04 07:42:56 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   lmp-runner runs the LunaMultiplayer server (Server/) and looks after it. A stop
//   (launchd, systemd, docker stop, Ctrl+C) reaches the server as the Ctrl+C it needs
//   to save the universe; its console stays open behind a local socket; it is started
//   again when it fails. This file reads the command line and hands over to
//   supervisor.rs (run) or control.rs (the other commands).
//
//   Usage (the full text is HELP below, printed by --help):
//     lmp-runner run [--data-dir DIR] [--server PATH] [options] [-- server options]
//     lmp-runner send <console line>   [--data-dir DIR | --socket PATH]
//     lmp-runner status|restart|stop   [--data-dir DIR | --socket PATH]
//     lmp-runner allow-part [--no-restart] <part name>...   [--data-dir | --socket]
//     lmp-runner --help | --version
//   Exit status: 0 done; 1 failed; 2 bad command line.
//   Unix only (macOS, Linux); on Windows it says so and exits (lmp-cs05 backlog).
//   FORK: lmp-cs05 -- CustomCodeDoc/change-sets/lmp-cs05-rust-runner.md
//   FORK: lmp-cs08 -- CustomCodeDoc/change-sets/lmp-cs08-allow-part.md (allow-part)
//-------------------------------------------------------------------------------------/
#![cfg_attr(not(unix), allow(dead_code))]

#[cfg(unix)]
mod backup;
#[cfg(unix)]
mod control;
mod modcontrol;
#[cfg(unix)]
mod supervisor;
#[cfg(unix)]
mod unix;

use std::path::PathBuf;
use std::time::Duration;

const HELP: &str = "\
lmp-runner - runs the LunaMultiplayer server and looks after it

Usage:
  lmp-runner run [options] [-- server options]
      Starts the server and stays in front of it until stopped. A stop signal
      (SIGTERM, SIGINT, SIGHUP) reaches the server as Ctrl+C, so it saves the
      universe before it closes; it is killed only if it has not closed after
      --stop-timeout seconds. A server that stops by itself is started again,
      waiting 5 s, 10 s, 20 s ... up to 5 min between tries.
    --data-dir DIR      the server's data folder (Config, Universe, Plugins, logs);
                        default $LMP_DATA_DIR, else the server's own folder
    --server PATH       the server program; default $LMP_SERVER, else
                        server/Server beside lmp-runner
    --socket PATH       the control socket; default DIR/runner/control.sock
    --stop-timeout N    seconds to wait for the server to save and close (60)
    --backup-keep N     copies of Universe kept in DIR/backups/runner-* (10);
                        one is made before each start, 0 makes none
    --no-restart        when the server stops by itself, stop too, with its status
    -- ...              everything after -- is passed to the server

  lmp-runner send <console line>
      Types a line into the server's console: /help, /countclients, /say ...
      (/restartserver is done by the runner, as a restart).
  lmp-runner status     says whether the server is running, since when, restarts
  lmp-runner restart    stops the server (it saves) and starts it again
  lmp-runner stop       stops the server (it saves), then the runner
  lmp-runner allow-part [--no-restart] <part name>...
      Adds the part names to <AllowedParts> in the server's
      Config/LMPModControl.xml, after a copy into DIR/backups/, and restarts the
      server (it saves) if nobody is online, so that it reads the file again.
      With players online it says who and does not restart: the parts are
      allowed from the next restart. Names: letters, digits, '.', '_' and '-'
      (not first).
    --no-restart        change the file only
      These five talk to a running lmp-runner through its control socket:
    --data-dir DIR      the same data folder as the runner's (or $LMP_DATA_DIR)
    --socket PATH       or the socket itself

  lmp-runner --help | --version

Exit status: 0 done; 1 failed; 2 bad command line.
More: LmpRustRunner/README.md in the LunaMultiplayer fork.
";

/// What `lmp-runner run` was asked to do.
#[derive(Debug)]
pub struct RunOptions {
    pub server: PathBuf,
    pub data_dir: PathBuf,
    pub socket: PathBuf,
    pub stop_timeout: Duration,
    pub backup_keep: usize,
    pub restart: bool,
    pub server_args: Vec<String>,
}

fn main() {
    let args: Vec<String> = std::env::args().skip(1).collect();
    std::process::exit(real_main(&args));
}

/// Runs one command line and returns the exit status.
fn real_main(args: &[String]) -> i32 {
    let Some(command) = args.first() else {
        eprint!("{HELP}");
        return 2;
    };
    match command.as_str() {
        "-h" | "--help" | "help" => {
            print!("{HELP}");
            0
        }
        "-V" | "--version" => {
            println!("lmp-runner {}", env!("CARGO_PKG_VERSION"));
            0
        }
        "run" | "send" | "status" | "restart" | "stop" | "allow-part" => {
            dispatch(command, &args[1..])
        }
        other => usage_error(&format!("unknown command '{other}'")),
    }
}

/// Prints a command-line error and returns 2.
fn usage_error(message: &str) -> i32 {
    eprintln!("error: {message} (lmp-runner --help)");
    2
}

#[cfg(unix)]
/// Hands a command to the part that runs it.
fn dispatch(command: &str, rest: &[String]) -> i32 {
    if command == "run" {
        return match parse_run(
            rest,
            &std::env::var_os("LMP_DATA_DIR"),
            &std::env::var_os("LMP_SERVER"),
        ) {
            Ok(options) => supervisor::run(options),
            Err(message) => usage_error(&message),
        };
    }
    match parse_client(command, rest, &std::env::var_os("LMP_DATA_DIR")) {
        Ok((socket, request)) => control::client(&socket, &request),
        Err(message) => usage_error(&message),
    }
}

#[cfg(not(unix))]
/// Says that this system is not supported yet.
fn dispatch(_command: &str, _rest: &[String]) -> i32 {
    eprintln!(
        "error: lmp-runner runs on macOS and Linux for now; Windows is a backlog item \
         (LmpRustRunner/README.md)"
    );
    1
}

/// Splits `--name value` and `--name=value`; returns the name and, if given inline, the value.
fn split_option(arg: &str) -> (&str, Option<&str>) {
    match arg.split_once('=') {
        Some((name, value)) if name.starts_with("--") => (name, Some(value)),
        _ => (arg, None),
    }
}

/// Takes an option's value, inline or from the next argument.
fn take_value<'a>(
    name: &str,
    inline: Option<&'a str>,
    rest: &'a [String],
    i: &mut usize,
) -> Result<&'a str, String> {
    if let Some(value) = inline {
        return Ok(value);
    }
    *i += 1;
    rest.get(*i)
        .map(String::as_str)
        .ok_or_else(|| format!("{name} needs a value"))
}

/// Reads the options of `lmp-runner run`; env_data and env_server are LMP_DATA_DIR and LMP_SERVER.
fn parse_run(
    rest: &[String],
    env_data: &Option<std::ffi::OsString>,
    env_server: &Option<std::ffi::OsString>,
) -> Result<RunOptions, String> {
    let mut server: Option<PathBuf> = env_server.as_ref().map(PathBuf::from);
    let mut data_dir: Option<PathBuf> = env_data.as_ref().map(PathBuf::from);
    let mut socket: Option<PathBuf> = None;
    let mut stop_timeout = 60u64;
    let mut backup_keep = 10usize;
    let mut restart = true;
    let mut server_args = Vec::new();

    let mut i = 0;
    while i < rest.len() {
        let (name, inline) = split_option(&rest[i]);
        match name {
            "--" => {
                server_args = rest[i + 1..].to_vec();
                break;
            }
            "--data-dir" => data_dir = Some(take_value(name, inline, rest, &mut i)?.into()),
            "--server" => server = Some(take_value(name, inline, rest, &mut i)?.into()),
            "--socket" => socket = Some(take_value(name, inline, rest, &mut i)?.into()),
            "--stop-timeout" => {
                let value = take_value(name, inline, rest, &mut i)?;
                stop_timeout = value
                    .parse()
                    .ok()
                    .filter(|n| (1..=3600).contains(n))
                    .ok_or_else(|| {
                        format!("--stop-timeout takes 1 to 3600 seconds, not '{value}'")
                    })?;
            }
            "--backup-keep" => {
                let value = take_value(name, inline, rest, &mut i)?;
                backup_keep = value
                    .parse()
                    .ok()
                    .filter(|n| *n <= 1000)
                    .ok_or_else(|| format!("--backup-keep takes 0 to 1000, not '{value}'"))?;
            }
            "--no-restart" if inline.is_none() => restart = false,
            other => return Err(format!("unknown option '{other}' for run")),
        }
        i += 1;
    }

    let server = match server {
        Some(path) => path,
        None => std::env::current_exe()
            .map_err(|e| format!("cannot find lmp-runner's own folder ({e}); give --server"))?
            .parent()
            .map(|dir| dir.join("server").join("Server"))
            .ok_or("cannot find lmp-runner's own folder; give --server")?,
    };
    let data_dir = match data_dir {
        Some(dir) => dir,
        None => server
            .parent()
            .map(PathBuf::from)
            .ok_or("cannot find the server's folder; give --data-dir")?,
    };
    let socket = socket.unwrap_or_else(|| default_socket(&data_dir));
    Ok(RunOptions {
        server,
        data_dir,
        socket,
        stop_timeout: Duration::from_secs(stop_timeout),
        backup_keep,
        restart,
        server_args,
    })
}

/// The control socket's place for a data folder.
fn default_socket(data_dir: &std::path::Path) -> PathBuf {
    data_dir.join("runner").join("control.sock")
}

/// Reads a client command (send, status, restart, stop, allow-part); returns the socket and the
/// request line.
fn parse_client(
    command: &str,
    rest: &[String],
    env_data: &Option<std::ffi::OsString>,
) -> Result<(PathBuf, String), String> {
    let mut data_dir: Option<PathBuf> = env_data.as_ref().map(PathBuf::from);
    let mut socket: Option<PathBuf> = None;
    let mut words: Vec<&str> = Vec::new();
    let mut restart = true;

    let mut i = 0;
    while i < rest.len() {
        let (name, inline) = split_option(&rest[i]);
        match name {
            "--data-dir" => data_dir = Some(take_value(name, inline, rest, &mut i)?.into()),
            "--socket" => socket = Some(take_value(name, inline, rest, &mut i)?.into()),
            "--no-restart" if command == "allow-part" && inline.is_none() => restart = false,
            "--" => {
                words.extend(rest[i + 1..].iter().map(String::as_str));
                break;
            }
            other if other.starts_with("--") => {
                return Err(format!("unknown option '{other}' for {command}"))
            }
            _ => words.push(&rest[i]),
        }
        i += 1;
    }

    let socket = match (socket, data_dir) {
        (Some(path), _) => path,
        (None, Some(dir)) => default_socket(&dir),
        (None, None) => {
            return Err(
                "which server? give --data-dir DIR (or set LMP_DATA_DIR) or --socket PATH".into(),
            )
        }
    };
    let request = match command {
        "send" if words.is_empty() => {
            return Err("send needs a console line, e.g. send /countclients".into())
        }
        "send" => format!("send {}", words.join(" ")),
        "allow-part" => {
            let names = modcontrol::check_part_names(&words)?;
            let option = if restart { "" } else { " --no-restart" };
            format!("allow-part{option} {}", names.join(" "))
        }
        _ if !words.is_empty() => {
            return Err(format!("{command} takes no words ('{}')", words.join(" ")))
        }
        _ => command.to_string(),
    };
    Ok((socket, request))
}

#[cfg(test)]
mod tests {
    use super::*;

    fn strings(list: &[&str]) -> Vec<String> {
        list.iter().map(|s| s.to_string()).collect()
    }

    #[test]
    fn run_defaults_follow_the_server() {
        let o = parse_run(&strings(&["--server", "/x/server/Server"]), &None, &None).unwrap();
        assert_eq!(o.data_dir, PathBuf::from("/x/server"));
        assert_eq!(o.socket, PathBuf::from("/x/server/runner/control.sock"));
        assert_eq!(o.stop_timeout, Duration::from_secs(60));
        assert_eq!(o.backup_keep, 10);
        assert!(o.restart);
    }

    #[test]
    fn run_reads_every_option() {
        let o = parse_run(
            &strings(&[
                "--server=/s/Server",
                "--data-dir",
                "/d",
                "--socket",
                "/k.sock",
                "--stop-timeout",
                "90",
                "--backup-keep=0",
                "--no-restart",
                "--",
                "--memorydiag",
            ]),
            &None,
            &None,
        )
        .unwrap();
        assert_eq!(o.server, PathBuf::from("/s/Server"));
        assert_eq!(o.data_dir, PathBuf::from("/d"));
        assert_eq!(o.socket, PathBuf::from("/k.sock"));
        assert_eq!(o.stop_timeout, Duration::from_secs(90));
        assert_eq!(o.backup_keep, 0);
        assert!(!o.restart);
        assert_eq!(o.server_args, strings(&["--memorydiag"]));
    }

    #[test]
    fn run_takes_the_environment_and_refuses_nonsense() {
        let env = Some(std::ffi::OsString::from("/env/data"));
        let o = parse_run(&strings(&["--server", "/s/Server"]), &env, &None).unwrap();
        assert_eq!(o.data_dir, PathBuf::from("/env/data"));
        assert!(parse_run(&strings(&["--stop-timeout", "0"]), &None, &None).is_err());
        assert!(parse_run(&strings(&["--bogus"]), &None, &None).is_err());
        assert!(parse_run(&strings(&["--data-dir"]), &None, &None).is_err());
    }

    #[test]
    fn client_builds_requests() {
        let (socket, request) = parse_client(
            "send",
            &strings(&["--data-dir", "/d", "/say", "hello there"]),
            &None,
        )
        .unwrap();
        assert_eq!(socket, PathBuf::from("/d/runner/control.sock"));
        assert_eq!(request, "send /say hello there");
        let (_, request) =
            parse_client("status", &strings(&["--socket", "/k.sock"]), &None).unwrap();
        assert_eq!(request, "status");
        assert!(parse_client("status", &strings(&[]), &None).is_err());
        assert!(parse_client("send", &strings(&["--data-dir", "/d"]), &None).is_err());
        assert!(parse_client("stop", &strings(&["--data-dir", "/d", "now"]), &None).is_err());
    }

    #[test]
    fn client_allow_part() {
        let d = Some(std::ffi::OsString::from("/d"));
        let (_, request) =
            parse_client("allow-part", &strings(&["a.v2", "b", "a.v2"]), &d).unwrap();
        assert_eq!(request, "allow-part a.v2 b");
        let (_, request) =
            parse_client("allow-part", &strings(&["x", "--no-restart"]), &d).unwrap();
        assert_eq!(request, "allow-part --no-restart x");
        assert!(parse_client("allow-part", &strings(&[]), &d).is_err());
        assert!(parse_client("allow-part", &strings(&["--no-restart"]), &d).is_err());
        assert!(parse_client("allow-part", &strings(&["a;b"]), &d).is_err());
        assert!(parse_client("allow-part", &strings(&["--", "-x"]), &d).is_err());
        assert!(parse_client("restart", &strings(&["--no-restart"]), &d).is_err());
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-04 - 0.1.0: First version (Chris: "Can you make a cs for a rust runner and
//              we will work on the OSX version for now").
// 2026-12-04 - 0.2.0: allow-part, lmp-cs08 (Chris: "'lmp-runner allow-part <name>...'
//              backs up LMPModControl.xml, adds the parts, and restarts the server
//              only when nobody is online (otherwise it says who is)").
//-------------------------------------------------------------------------------------/
