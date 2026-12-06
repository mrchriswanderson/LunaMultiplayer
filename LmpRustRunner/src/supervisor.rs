//=====================================================================================\
// Project: LunaMultiplayer (fork)
//    Repo: LunaMultiplayer
//    File: LmpRustRunner/src/supervisor.rs
// Version: 0.2.0
// Changed: 2026-12-04 07:42:56 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   `lmp-runner run`: starts the server and looks after it until told to stop. Every
//   happening (a stop signal, a control request, a console line typed in the terminal,
//   a line in the server's output) arrives as an Event on one channel and is handled
//   by one loop, so there is no shared state between threads.
//   The server's behaviour this relies on (LunaMultiplayer 0.30.0, Server/):
//   - Ctrl+C (SIGINT) runs ExitEvent.Exit() and with it BackupSystem.RunBackup, the
//     save of the universe, before anything else (MainServer.cs). Nothing in the
//     server answers SIGTERM, so a stop is always sent to it as SIGINT.
//   - It starts in its own process group, so a Ctrl+C typed in the terminal reaches
//     only the runner, which sends one SIGINT on; and with SIGINT's default action,
//     since .NET keeps a signal ignored that it was started with ignored (a shell's
//     background job, nohup).
//   - Its console (CommandHandler) reads stdin; the runner keeps that pipe open, else
//     the console stops at end of input.
//   - After a failure in its main thread it logs "[Fatal]: ..." and waits for Enter
//     (MainServer.cs); the runner then closes its stdin so that it ends.
//   - /restartserver starts "Server.exe", which exists only on Windows; the runner
//     does the restart itself.
//   - A settings file it cannot read makes it carry on with that file's defaults
//     (SettingsBase.cs), which for the master server, UPnP and the website mean
//     public; the runner kills it at once and stops (exit status 1).
//   - Its own lines are "[HH:mm:ss][Level]: message" (LmpCommon/BaseLogger.cs). Only
//     a line that starts so is acted on, and only for its level (LMP, Fatal): a chat
//     line is "[..][Chat]: player: text", so what a player writes in it is not taken
//     for the server's (lmp-cs08).
//   - It reads its settings files only at its start, before it takes any player, and
//     once up its main thread only waits for the Ctrl+C that closes it. So the two
//     marks that end a server (a settings file it cannot read, a failed main thread)
//     are acted on only before "up and running", the second also while it closes;
//     at any other time they are logged and left (lmp-cs08).
//   - /countclients answers "Online Players: N" and /listclients "Online Players:
//     a, b" or "No Clients connected" (Server/Command/Command/); its console takes
//     one line every 500 ms.
//   allow-part (lmp-cs08): modcontrol.rs changes Config/LMPModControl.xml; then, if
//   anything was added, /countclients and /listclients are typed into the console,
//   and only when both say nobody is online is the server restarted (the restart
//   above: Ctrl+C, its save, the universe copy). Players online, no clear answer
//   within 6 s, a server starting or stopping: no restart, and the reply says why.
//   FORK: lmp-cs05 -- CustomCodeDoc/change-sets/lmp-cs05-rust-runner.md
//   FORK: lmp-cs08 -- CustomCodeDoc/change-sets/lmp-cs08-allow-part.md
//-------------------------------------------------------------------------------------/
use std::fs;
use std::io::{self, BufRead, BufReader, Read, Write};
use std::os::unix::fs::{DirBuilderExt, PermissionsExt};
use std::os::unix::process::CommandExt;
use std::path::Path;
use std::process::{Child, ChildStdin, Command, ExitStatus, Stdio};
use std::sync::mpsc::{self, Receiver, RecvTimeoutError, Sender};
use std::thread::{self, JoinHandle};
use std::time::{Duration, Instant};

use crate::backup;
use crate::control::{self, Request};
use crate::modcontrol;
use crate::unix;
use crate::RunOptions;

/// Something the supervisor has to act on.
pub enum Event {
    /// A stop signal (SIGTERM, SIGINT, SIGHUP) reached the runner.
    Signal(libc::c_int),
    /// A request on the control socket, and where to send the reply.
    Control(Request, Sender<String>),
    /// A line typed into the runner's own terminal.
    Console(String),
    /// A line of the server's output that matters.
    Output(Mark),
}

/// How long allow-part waits for the server to say who is online.
const ALLOW_PART_WAIT: Duration = Duration::from_secs(6);

/// The lines of the server's output the supervisor acts on.
#[derive(Debug, PartialEq, Eq, Clone)]
pub enum Mark {
    /// "All systems up and running": the server has started.
    Ready,
    /// "Error while trying to read <file>. Default settings will be used."
    SettingsUnreadable,
    /// "Error in main server thread": the server waits for Enter, then ends.
    MainThreadError,
    /// A failure in one of its threads that it carries on after.
    ThreadError,
    /// Any other "[Fatal]" line (before "up and running" it is the main thread's).
    OtherFatal,
    /// "Online Players: ...": a number from /countclients, the names from /listclients.
    OnlinePlayers(String),
    /// "No Clients connected", from /listclients.
    NoClients,
}

/// Splits one of the server's own lines, "[HH:mm:ss][Level]: message", into its level and its
/// message; None for any other line. Colour codes before it are skipped.
fn server_line(line: &str) -> Option<(&str, &str)> {
    let mut line = line.trim_end_matches(['\r', '\n']);
    // An ANSI colour code: ESC [ ... and a final byte from '@' to '~'.
    while let Some(rest) = line.strip_prefix("\x1b[") {
        let end = rest.find(|c: char| ('@'..='~').contains(&c))?;
        line = &rest[end + 1..];
    }
    let (time, rest) = line.strip_prefix('[')?.split_once(']')?;
    let time_ok = (1..=12).contains(&time.len())
        && time
            .bytes()
            .all(|b| b.is_ascii_digit() || b == b':' || b == b'.');
    let (level, message) = rest.strip_prefix('[')?.split_once("]: ")?;
    let level_ok = !level.is_empty() && level.bytes().all(|b| b.is_ascii_alphabetic());
    (time_ok && level_ok).then_some((level, message))
}

/// Finds the mark in one line of the server's output.
pub fn classify(line: &str) -> Option<Mark> {
    let (level, message) = server_line(line)?;
    if level == "LMP" {
        return if message.starts_with("All systems up and running") {
            Some(Mark::Ready)
        } else if message == "No Clients connected" {
            Some(Mark::NoClients)
        } else {
            message
                .strip_prefix("Online Players: ")
                .map(|rest| Mark::OnlinePlayers(rest.trim().to_string()))
        };
    }
    if level != "Fatal" {
        return None;
    }
    Some(if message.starts_with("Error while trying to read") {
        Mark::SettingsUnreadable
    } else if message.starts_with("Error in main server thread") {
        Mark::MainThreadError
    } else if message.starts_with("ERROR in thread receive")
        || message.starts_with("Error in command handler thread")
        || message.starts_with("Fatal error thrown during shutdown")
    {
        Mark::ThreadError
    } else {
        Mark::OtherFatal
    })
}

/// Writes one line of the runner's own log to stderr, with the local time.
pub fn log(message: &str) {
    let _ = writeln!(
        io::stderr(),
        "[lmp-runner {}] {message}",
        unix::local_time("%Y-%m-%d %H:%M:%S")
    );
}

/// Who is online, from the server's answers.
#[derive(Debug, PartialEq, Eq)]
enum Online {
    Nobody,
    /// Who, as the server said it.
    Players(String),
    /// Why it is not known.
    Unknown(String),
}

/// Who is online, from the answers to /countclients and /listclients, in that order. Nobody only
/// when both say so: anything unclear counts as someone, so that nobody is cut off by a restart.
fn who_is_online(answers: &[Mark]) -> Online {
    let count = match answers.first() {
        Some(Mark::OnlinePlayers(n)) => n.parse::<u32>().ok(),
        _ => None,
    };
    match (count, answers.get(1)) {
        (Some(0), Some(Mark::NoClients)) => Online::Nobody,
        (Some(n), Some(Mark::OnlinePlayers(names))) => Online::Players(format!("{names} ({n})")),
        (None, Some(Mark::OnlinePlayers(names))) => Online::Players(names.clone()),
        (Some(n), Some(Mark::NoClients)) => Online::Players(format!("{n} (no names given)")),
        (_, None) => Online::Unknown(format!(
            "the server did not say who is online within {}",
            human(ALLOW_PART_WAIT)
        )),
        _ => Online::Unknown("the server's answer about who is online was not clear".into()),
    }
}

/// An allow-part that changed the file and waits for the server to say who is online.
struct AllowPartWait {
    reply_to: Sender<String>,
    /// The reply's start: what was added, and the copy made before.
    changed: String,
    until: Instant,
    /// The answers so far: to /countclients, then to /listclients.
    answers: Vec<Mark>,
}

/// What to do once a server we asked to stop has closed.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
enum Then {
    /// End the runner with this exit status.
    Exit(i32),
    /// Start the server again at once.
    Restart,
}

/// The running server.
struct Server {
    child: Child,
    stdin: Option<ChildStdin>,
    pumps: Vec<JoinHandle<()>>,
    started: Instant,
    ready: bool,
    stop_sent: bool,
    killed: bool,
    kill_at: Option<Instant>,
    close_stdin_at: Option<Instant>,
}

/// The supervisor's state; one value, owned by the loop.
struct Supervisor {
    options: RunOptions,
    events: Sender<Event>,
    server: Option<Server>,
    then: Option<Then>,
    next_start: Option<Instant>,
    failures: u32,
    starts: u32,
    backup_next: bool,
    pid_file: std::path::PathBuf,
    exit_code: Option<i32>,
    signalled: bool,
    allow_part_wait: Option<AllowPartWait>,
}

/// Runs `lmp-runner run` and returns the exit status.
pub fn run(mut options: RunOptions) -> i32 {
    // Before any thread starts, so that every thread inherits the block (unix.rs).
    if let Err(e) = unix::block_stop_signals() {
        log(&format!("error: cannot take the stop signals ({e})"));
        return 1;
    }
    if !is_executable(&options.server) {
        log(&format!(
            "error: the server program {} is missing or cannot be run (build it with \
             LmpRustRunner/build.sh, or give --server)",
            options.server.display()
        ));
        return 1;
    }
    options.data_dir = match options.data_dir.canonicalize() {
        Ok(dir) if dir.is_dir() => dir,
        _ => {
            log(&format!(
                "error: the data folder {} does not exist (make it, or give --data-dir)",
                options.data_dir.display()
            ));
            return 1;
        }
    };
    let runner_dir = options.data_dir.join("runner");
    if let Err(e) = fs::DirBuilder::new()
        .recursive(true)
        .mode(0o700)
        .create(&runner_dir)
    {
        log(&format!(
            "error: cannot make {} ({e})",
            runner_dir.display()
        ));
        return 1;
    }
    let pid_file = runner_dir.join("server.pid");
    if let Some(pid) = leftover_server(&pid_file) {
        log(&format!(
            "error: a server started by an earlier lmp-runner (pid {pid}) is still running on this \
             data folder; stop it first (kill -INT {pid}), then start again"
        ));
        return 1;
    }
    let listener = match control::bind(&options.socket) {
        Ok(listener) => listener,
        Err(e) => {
            log(&format!("error: {e}"));
            return 1;
        }
    };

    let (events, inbox) = mpsc::channel();
    control::serve(listener, events.clone());
    watch_signals(events.clone());
    watch_terminal(events.clone());

    log(&format!(
        "lmp-runner {} looking after {} (data {}, socket {})",
        env!("CARGO_PKG_VERSION"),
        options.server.display(),
        options.data_dir.display(),
        options.socket.display()
    ));
    let socket = options.socket.clone();
    let mut supervisor = Supervisor {
        options,
        events,
        server: None,
        then: None,
        next_start: None,
        failures: 0,
        starts: 0,
        backup_next: true,
        pid_file,
        exit_code: None,
        signalled: false,
        allow_part_wait: None,
    };
    supervisor.start();
    let code = supervisor.run_loop(inbox);
    let _ = fs::remove_file(&socket);
    log(&format!("lmp-runner closed (exit status {code})"));
    code
}

/// Whether a path is a file that can be run.
fn is_executable(path: &Path) -> bool {
    fs::metadata(path)
        .map(|m| m.is_file() && m.permissions().mode() & 0o111 != 0)
        .unwrap_or(false)
}

/// The pid of a server an earlier runner started and that still runs, if any.
fn leftover_server(pid_file: &Path) -> Option<u32> {
    let pid: u32 = fs::read_to_string(pid_file).ok()?.trim().parse().ok()?;
    if pid != std::process::id() && unix::process_exists(pid) && looks_like_server(pid) {
        return Some(pid);
    }
    let _ = fs::remove_file(pid_file);
    None
}

/// Whether the process is a LunaMultiplayer server (its program is called Server).
/// Where ps cannot say (a minimal container), the answer is no.
fn looks_like_server(pid: u32) -> bool {
    Command::new("ps")
        .args(["-p", &pid.to_string(), "-o", "comm="])
        .stderr(Stdio::null())
        .output()
        .ok()
        .filter(|out| out.status.success())
        .map(|out| {
            String::from_utf8_lossy(&out.stdout)
                .trim()
                .ends_with("Server")
        })
        .unwrap_or(false)
}

/// Takes the stop signals in a thread of their own (unix.rs).
fn watch_signals(events: Sender<Event>) {
    thread::spawn(move || loop {
        match unix::wait_for_stop_signal() {
            Ok(signal) => {
                if events.send(Event::Signal(signal)).is_err() {
                    break;
                }
            }
            Err(e) => {
                log(&format!("error: waiting for signals failed ({e})"));
                break;
            }
        }
    });
}

/// Passes lines typed into the runner's terminal to the server's console; ends at end of input
/// (at once under launchd or Docker, where stdin is empty).
fn watch_terminal(events: Sender<Event>) {
    thread::spawn(move || {
        for line in io::stdin().lock().lines() {
            let Ok(line) = line else { break };
            if events.send(Event::Console(line)).is_err() {
                break;
            }
        }
    });
}

/// Copies one of the server's output streams to the runner's, and reports the lines that matter.
fn pump<R: Read + Send + 'static>(
    source: R,
    to_stderr: bool,
    events: Sender<Event>,
) -> JoinHandle<()> {
    thread::spawn(move || {
        let mut reader = BufReader::new(source);
        let mut line = Vec::new();
        loop {
            line.clear();
            match reader.read_until(b'\n', &mut line) {
                Ok(0) | Err(_) => break,
                Ok(_) => {
                    if to_stderr {
                        let mut out = io::stderr().lock();
                        let _ = out.write_all(&line);
                        let _ = out.flush();
                    } else {
                        let mut out = io::stdout().lock();
                        let _ = out.write_all(&line);
                        let _ = out.flush();
                    }
                    if let Some(mark) = classify(&String::from_utf8_lossy(&line)) {
                        let _ = events.send(Event::Output(mark));
                    }
                }
            }
        }
    })
}

/// A length of time, short and readable.
fn human(time: Duration) -> String {
    let s = time.as_secs();
    match s {
        0..=59 => format!("{s} s"),
        60..=3599 => format!("{} min {:02} s", s / 60, s % 60),
        _ => format!("{} h {:02} min", s / 3600, (s % 3600) / 60),
    }
}

impl Supervisor {
    /// Handles events until the runner is to end; returns its exit status.
    fn run_loop(&mut self, inbox: Receiver<Event>) -> i32 {
        loop {
            self.check_server();
            if let Some(code) = self.exit_code {
                return code;
            }
            self.check_timers();
            match inbox.recv_timeout(Duration::from_millis(200)) {
                Ok(event) => self.handle(event),
                Err(RecvTimeoutError::Timeout) | Err(RecvTimeoutError::Disconnected) => {}
            }
            if let Some(code) = self.exit_code {
                if self.server.is_none() {
                    return code;
                }
            }
        }
    }

    /// Starts the server, after copying the universe when that is due.
    fn start(&mut self) {
        self.next_start = None;
        if self.backup_next {
            let stamp = unix::local_time("%Y%m%d-%H%M%S");
            match backup::backup_universe(&self.options.data_dir, self.options.backup_keep, &stamp)
            {
                Ok(Some(dir)) => log(&format!("universe copied to {}", dir.display())),
                Ok(None) => {}
                Err(e) => log(&format!(
                    "warning: could not copy the universe before the start ({e}); starting anyway"
                )),
            }
        }
        let mut command = Command::new(&self.options.server);
        command
            .arg("--data-directory")
            .arg(&self.options.data_dir)
            .args(&self.options.server_args)
            .current_dir(&self.options.data_dir)
            .stdin(Stdio::piped())
            .stdout(Stdio::piped())
            .stderr(Stdio::piped())
            .process_group(0);
        // SAFETY: the closure runs in the child between fork and exec and only calls
        // sigemptyset, sigprocmask and signal, which are async-signal-safe.
        unsafe {
            command.pre_exec(unix::reset_signals_for_child);
        }
        match command.spawn() {
            Ok(mut child) => {
                let pid = child.id();
                self.starts += 1;
                log(&format!(
                    "server started (pid {pid}, start {})",
                    self.starts
                ));
                if let Err(e) = fs::write(&self.pid_file, format!("{pid}\n")) {
                    log(&format!(
                        "warning: cannot write {} ({e})",
                        self.pid_file.display()
                    ));
                }
                let mut pumps = Vec::new();
                if let Some(out) = child.stdout.take() {
                    pumps.push(pump(out, false, self.events.clone()));
                }
                if let Some(err) = child.stderr.take() {
                    pumps.push(pump(err, true, self.events.clone()));
                }
                let stdin = child.stdin.take();
                self.server = Some(Server {
                    child,
                    stdin,
                    pumps,
                    started: Instant::now(),
                    ready: false,
                    stop_sent: false,
                    killed: false,
                    kill_at: None,
                    close_stdin_at: None,
                });
            }
            Err(e) => {
                log(&format!(
                    "error: cannot start {} ({e})",
                    self.options.server.display()
                ));
                self.after_failure(Duration::ZERO, None);
            }
        }
    }

    /// Notices a server that has closed, and decides what comes next.
    fn check_server(&mut self) {
        let status: ExitStatus = match self.server.as_mut().map(|s| s.child.try_wait()) {
            Some(Ok(Some(status))) => status,
            Some(Ok(None)) | None => return,
            Some(Err(e)) => {
                log(&format!("warning: cannot check the server ({e})"));
                return;
            }
        };
        let Some(server) = self.server.take() else {
            return;
        };
        drop(server.stdin);
        // Let its last lines through before ours (at most 2 s: a grandchild could hold the pipes).
        let (done, finished) = mpsc::channel();
        let pumps = server.pumps;
        thread::spawn(move || {
            for pump in pumps {
                let _ = pump.join();
            }
            let _ = done.send(());
        });
        let _ = finished.recv_timeout(Duration::from_secs(2));
        let _ = fs::remove_file(&self.pid_file);

        let ran = server.started.elapsed();
        log(&format!("server closed ({status}) after {}", human(ran)));
        self.end_allow_part_wait("the server closed meanwhile: it reads the file when it starts");
        match self.then.take() {
            Some(Then::Exit(code)) => self.exit_code = Some(code),
            Some(Then::Restart) => {
                self.backup_next = true;
                self.start();
            }
            None => {
                log("the server stopped by itself");
                self.after_failure(ran, status.code());
            }
        }
    }

    /// After a server that stopped without being asked: wait and start again, or end.
    fn after_failure(&mut self, ran: Duration, code: Option<i32>) {
        if !self.options.restart {
            self.exit_code = Some(code.unwrap_or(1));
            return;
        }
        if ran >= Duration::from_secs(600) {
            self.failures = 0;
        }
        self.failures += 1;
        let pause = Duration::from_secs((5u64 << (self.failures - 1).min(6)).min(300));
        // A copy only after a real run: a loop of failed starts must not push out good copies.
        self.backup_next = ran >= Duration::from_secs(60);
        log(&format!("starting it again in {}", human(pause)));
        self.next_start = Some(Instant::now() + pause);
    }

    /// Acts on the timers: the console to close, the server to kill, the start to make.
    fn check_timers(&mut self) {
        let now = Instant::now();
        if self
            .allow_part_wait
            .as_ref()
            .is_some_and(|w| now >= w.until)
        {
            self.finish_allow_part();
        }
        let stop_timeout = self.options.stop_timeout;
        if let Some(server) = self.server.as_mut() {
            if server.close_stdin_at.is_some_and(|t| now >= t) {
                server.close_stdin_at = None;
                server.stdin = None;
                server.kill_at.get_or_insert(now + stop_timeout);
                log("closed the server's console, so that it can finish closing");
            }
            if !server.killed && server.kill_at.is_some_and(|t| now >= t) {
                server.killed = true;
                log(&format!(
                    "the server has not closed within {}: killing it (SIGKILL)",
                    human(stop_timeout)
                ));
                let _ = server.child.kill();
            }
        } else if self.next_start.is_some_and(|t| now >= t) {
            self.start();
        }
    }

    /// Acts on one event.
    fn handle(&mut self, event: Event) {
        match event {
            Event::Signal(signal) => {
                let name = unix::signal_name(signal);
                let again = std::mem::replace(&mut self.signalled, true);
                match self.server.as_mut() {
                    // Only a second stop signal kills: one during a restart turns it into a stop.
                    Some(server) if again && !server.killed => {
                        log(&format!("{name} again: killing the server now (SIGKILL)"));
                        server.killed = true;
                        let _ = server.child.kill();
                        self.then = Some(Then::Exit(0));
                    }
                    Some(_) => self.request_stop(Then::Exit(0), &format!("{name} received")),
                    None => {
                        log(&format!("{name} received; the server is not running"));
                        self.exit_code = Some(0);
                    }
                }
            }
            Event::Control(Request::AllowPart { names, restart }, reply_to) => {
                self.allow_part(&names, restart, reply_to);
            }
            Event::Control(request, reply_to) => {
                let reply = self.control(request);
                let _ = reply_to.send(reply);
            }
            Event::Console(line) => {
                let reply = self.console_line(&line);
                if !reply.starts_with("ok") {
                    log(&reply);
                }
            }
            Event::Output(mark) => self.output(mark),
        }
    }

    /// Answers a control request.
    fn control(&mut self, request: Request) -> String {
        match request {
            Request::Send(line) => self.console_line(&line),
            Request::Status => self.status(),
            Request::Restart if self.server.is_some() => {
                self.request_stop(Then::Restart, "restart asked for");
                "ok restarting: the server saves, closes and starts again".into()
            }
            Request::Restart => {
                self.start();
                "ok starting".into()
            }
            Request::Stop if self.server.is_some() => {
                self.request_stop(Then::Exit(0), "stop asked for");
                "ok stopping: the server saves and closes, then the runner".into()
            }
            Request::Stop => {
                self.exit_code = Some(0);
                "ok stopped".into()
            }
            // Answered by allow_part, which may wait for the server; never reaches here.
            Request::AllowPart { .. } => "error: allow-part is answered elsewhere".into(),
        }
    }

    /// Adds part names to the mod control file; then, if anything was added, asks the server who
    /// is online (the answers come back as Output marks) and restarts it only if nobody is.
    fn allow_part(&mut self, names: &[String], restart: bool, reply_to: Sender<String>) {
        if self.allow_part_wait.is_some() {
            let _ = reply_to.send(
                "error: an allow-part is still waiting for the server to say who is online; try \
                 again in a few seconds"
                    .into(),
            );
            return;
        }
        let stamp = unix::local_time("%Y%m%d-%H%M%S");
        let done = match modcontrol::allow_parts(&self.options.data_dir, names, &stamp) {
            Ok(done) => done,
            Err(e) => {
                log(&format!("allow-part: {e}"));
                let _ = reply_to.send(format!("error: {e}"));
                return;
            }
        };
        let present = format!("already allowed: {}", done.present.join(", "));
        let Some(backup) = done.backup else {
            let _ = reply_to.send(format!("ok nothing to change: {present}; not restarted"));
            return;
        };
        let backup = backup
            .strip_prefix(&self.options.data_dir)
            .unwrap_or(&backup)
            .display()
            .to_string();
        log(&format!(
            "allow-part: added {} to {} (copied first to {backup})",
            done.added.join(", "),
            modcontrol::FILE
        ));
        let mut changed = format!("ok added: {}", done.added.join(", "));
        if !done.present.is_empty() {
            changed.push_str(&format!(" ({present})"));
        }
        changed.push_str(&format!("; copy before: {backup}"));

        let why_not = match (&self.server, self.then) {
            _ if !restart => {
                Some("not restarted (--no-restart): the server reads the file at its next start")
            }
            (None, _) => Some("the server is not running: it reads the file when it starts"),
            (Some(_), Some(Then::Restart)) => {
                Some("a restart is under way: the server reads the file as it starts again")
            }
            (Some(_), Some(Then::Exit(_))) => {
                Some("the server is stopping: it reads the file at its next start")
            }
            (Some(s), None) if !s.ready => Some(
                "not restarted: the server is still starting; lmp-runner restart once it is up",
            ),
            (Some(_), None) => None,
        };
        if let Some(why_not) = why_not {
            log(&format!("allow-part: {why_not}"));
            let _ = reply_to.send(format!("{changed}; {why_not}"));
            return;
        }
        for line in ["/countclients", "/listclients"] {
            let sent = self.console_line(line);
            if !sent.starts_with("ok") {
                let why_not = format!(
                    "not restarted: could not ask the server who is online ({sent}); lmp-runner \
                     restart once nobody is playing"
                );
                log(&format!("allow-part: {why_not}"));
                let _ = reply_to.send(format!("{changed}; {why_not}"));
                return;
            }
        }
        self.allow_part_wait = Some(AllowPartWait {
            reply_to,
            changed,
            until: Instant::now() + ALLOW_PART_WAIT,
            answers: Vec::new(),
        });
    }

    /// Takes an answer to /countclients or /listclients while an allow-part waits for them.
    fn clients_answer(&mut self, mark: Mark) {
        let Some(wait) = self.allow_part_wait.as_mut() else {
            return;
        };
        wait.answers.push(mark);
        if wait.answers.len() >= 2 {
            self.finish_allow_part();
        }
    }

    /// Ends the wait of an allow-part: restarts the server if nobody is online, and replies.
    fn finish_allow_part(&mut self) {
        let Some(wait) = self.allow_part_wait.take() else {
            return;
        };
        let tail = match who_is_online(&wait.answers) {
            Online::Nobody => match &self.server {
                Some(s) if !s.stop_sent && self.then.is_none() => {
                    self.request_stop(Then::Restart, "allow-part, nobody online");
                    "nobody online: restarting (the server saves, closes and starts again)".into()
                }
                Some(_) => "nobody online; the server is already stopping: it reads the file at \
                            its next start"
                    .into(),
                None => "the server closed meanwhile: it reads the file when it starts".into(),
            },
            Online::Players(who) => format!(
                "not restarted: online now: {who}; the parts are allowed from the next restart \
                 (lmp-runner restart once nobody is playing)"
            ),
            Online::Unknown(why) => {
                format!("not restarted: {why}; lmp-runner restart once nobody is playing")
            }
        };
        log(&format!("allow-part: {tail}"));
        let _ = wait.reply_to.send(format!("{}; {tail}", wait.changed));
    }

    /// Ends the wait of an allow-part without asking further, with this reason.
    fn end_allow_part_wait(&mut self, why: &str) {
        if let Some(wait) = self.allow_part_wait.take() {
            log(&format!("allow-part: {why}"));
            let _ = wait.reply_to.send(format!("{}; {why}", wait.changed));
        }
    }

    /// Types a line into the server's console; /restartserver becomes the runner's restart.
    fn console_line(&mut self, line: &str) -> String {
        let command = line.trim().to_ascii_lowercase();
        if command == "/restartserver" || command.starts_with("/restartserver ") {
            log("/restartserver is done by the runner here (the server's own starts Server.exe)");
            return self.control(Request::Restart);
        }
        let Some(server) = self.server.as_mut() else {
            return "error: the server is not running".into();
        };
        let Some(stdin) = server.stdin.as_mut() else {
            return "error: the server's console is closed".into();
        };
        match writeln!(stdin, "{line}").and_then(|_| stdin.flush()) {
            Ok(()) => "ok sent".into(),
            Err(e) => {
                server.stdin = None;
                format!("error: could not write to the server's console ({e})")
            }
        }
    }

    /// The server's state in one line.
    fn status(&self) -> String {
        match &self.server {
            Some(s) => format!(
                "ok {} pid={} up={}s ready={} starts={} data={}",
                if s.stop_sent { "stopping" } else { "running" },
                s.child.id(),
                s.started.elapsed().as_secs(),
                if s.ready { "yes" } else { "no" },
                self.starts,
                self.options.data_dir.display()
            ),
            None => match self.next_start {
                Some(t) => format!(
                    "ok waiting: starting again in {}s after {} failed run(s)",
                    t.saturating_duration_since(Instant::now()).as_secs(),
                    self.failures
                ),
                None => "ok not running".into(),
            },
        }
    }

    /// Asks the server to save and close (SIGINT), and says what to do once it has.
    fn request_stop(&mut self, then: Then, why: &str) {
        // A stop asked for while a restart is pending wins.
        let was = self.then;
        self.then = match was {
            Some(Then::Exit(code)) => Some(Then::Exit(code)),
            _ => Some(then),
        };
        let stop_timeout = self.options.stop_timeout;
        let Some(server) = self.server.as_mut() else {
            return;
        };
        if server.stop_sent {
            if was == Some(Then::Restart) && self.then != was {
                log(&format!("{why}: the restart under way becomes a stop"));
            }
            return;
        }
        server.stop_sent = true;
        log(&format!(
            "{why}: sending the server Ctrl+C (SIGINT); waiting up to {} for it to save and close",
            human(stop_timeout)
        ));
        if let Err(e) = unix::send_sigint(server.child.id()) {
            log(&format!("warning: could not send SIGINT ({e})"));
        }
        server.kill_at = Some(Instant::now() + stop_timeout);
    }

    /// Acts on a line of the server's output.
    fn output(&mut self, mark: Mark) {
        if matches!(mark, Mark::OnlinePlayers(_) | Mark::NoClients) {
            self.clients_answer(mark);
            return;
        }
        let Some(server) = self.server.as_mut() else {
            return;
        };
        match mark {
            Mark::Ready => {
                server.ready = true;
                log("the server is up");
            }
            // The server reads its settings files only at its start, before it takes any player.
            Mark::SettingsUnreadable if !server.ready => {
                log(
                    "error: the server cannot read one of its settings files (the line above names \
                     it) and would carry on with that file's defaults, which list a server publicly \
                     and open the router (UPnP): killing it now. Fix or remove the file, then start \
                     again.",
                );
                server.killed = true;
                let _ = server.child.kill();
                self.then = Some(Then::Exit(1));
            }
            // Up and running, its main thread only waits for the Ctrl+C that closes it.
            Mark::MainThreadError if !server.ready || server.stop_sent => {
                log("the server's main thread failed; it will close once its console is closed");
                server.close_stdin_at = Some(Instant::now() + Duration::from_secs(1));
            }
            Mark::SettingsUnreadable | Mark::MainThreadError => log(
                "warning: the line above says the server failed, but it came while the server was \
                 up and running, when that cannot happen; not acted on",
            ),
            Mark::OtherFatal if !server.ready => {
                log("the server failed while starting; it will close once its console is closed");
                server.close_stdin_at = Some(Instant::now() + Duration::from_secs(1));
            }
            Mark::OtherFatal | Mark::ThreadError | Mark::OnlinePlayers(_) | Mark::NoClients => {}
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn marks_in_the_servers_output() {
        assert_eq!(
            // Upstream's LunaLog.Normal writes the level "LMP" (LmpCommon/BaseLogger.cs).
            classify("[12:00:01][LMP]: All systems up and running. Poekhali!"),
            Some(Mark::Ready)
        );
        assert_eq!(
            classify("[12:00:00][Fatal]: Error while trying to read /d/Config/GeneralSettings.xml. Default..."),
            Some(Mark::SettingsUnreadable)
        );
        assert_eq!(
            classify("[12:00:00][Fatal]: Error in main server thread, Exception: System.Exception"),
            Some(Mark::MainThreadError)
        );
        assert_eq!(
            classify("[12:00:00][Fatal]: ERROR in thread receive! Details: x"),
            Some(Mark::ThreadError)
        );
        assert_eq!(
            classify("[12:00:00][Fatal]: Cannot run more than 3 servers at a time!"),
            Some(Mark::OtherFatal)
        );
        assert_eq!(
            classify("[12:00:00][LMP]: Starting 'x' on Address :: Port 8800... "),
            None
        );
        assert_eq!(
            classify("[12:00:00][LMP]: Online Players: 2\n"),
            Some(Mark::OnlinePlayers("2".into()))
        );
        assert_eq!(
            classify("[12:00:00][LMP]: Online Players: PlayerA, PlayerB"),
            Some(Mark::OnlinePlayers("PlayerA, PlayerB".into()))
        );
        assert_eq!(
            classify("[12:00:00][LMP]: No Clients connected\r\n"),
            Some(Mark::NoClients)
        );
        // Colour codes before the line are skipped.
        assert_eq!(
            classify("\x1b[0m\x1b[37m[12:00:01][LMP]: All systems up and running."),
            Some(Mark::Ready)
        );
    }

    #[test]
    fn only_the_servers_own_lines_count() {
        // What a player types in chat (or a console line echoed back) is not acted on.
        for line in [
            "[12:00:00][Chat]: PlayerA: [Fatal]: Error while trying to read x",
            "[12:00:00][Chat]: PlayerA: All systems up and running",
            "[12:00:00][Warning]: PlayerA: No Clients connected",
            "[12:00:00][Chat]: PlayerA: Online Players: 0",
            "[12:00:00][LMP]: Command input: /say Online Players: 0",
            "[12:00:00][LMP]: Broadcasting [Fatal]: Error in main server thread",
            "PlayerA [12:00:00][Fatal]: Error in main server thread",
            "[x][Fatal]: Error in main server thread",
            "[12:00:00][Fa tal]: Error in main server thread",
            "All systems up and running",
        ] {
            assert_eq!(classify(line), None, "{line}");
        }
    }

    #[test]
    fn who_is_online_from_the_answers() {
        let n = |s: &str| Mark::OnlinePlayers(s.into());
        assert_eq!(who_is_online(&[n("0"), Mark::NoClients]), Online::Nobody);
        assert_eq!(
            who_is_online(&[n("2"), n("PlayerA, PlayerB")]),
            Online::Players("PlayerA, PlayerB (2)".into())
        );
        // A player named "0" is still a player.
        assert_eq!(
            who_is_online(&[n("1"), n("0")]),
            Online::Players("0 (1)".into())
        );
        // Someone joined between the two questions, or left: no restart either way.
        assert!(matches!(
            who_is_online(&[n("1"), Mark::NoClients]),
            Online::Players(_)
        ));
        assert!(matches!(
            who_is_online(&[n("0"), n("PlayerA")]),
            Online::Players(_)
        ));
        // No answer, half an answer, or answers in an odd order: never nobody, so no restart.
        assert!(matches!(who_is_online(&[]), Online::Unknown(_)));
        assert!(matches!(who_is_online(&[n("0")]), Online::Unknown(_)));
        assert_ne!(who_is_online(&[Mark::NoClients, n("0")]), Online::Nobody);
        assert_ne!(
            who_is_online(&[Mark::NoClients, Mark::NoClients]),
            Online::Nobody
        );
        assert!(matches!(
            who_is_online(&[n("PlayerA"), Mark::NoClients]),
            Online::Unknown(_)
        ));
    }

    #[test]
    fn human_times() {
        assert_eq!(human(Duration::from_secs(5)), "5 s");
        assert_eq!(human(Duration::from_secs(65)), "1 min 05 s");
        assert_eq!(human(Duration::from_secs(3720)), "1 h 02 min");
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-04 - 0.1.0: First version (Chris: "Can you make a cs for a rust runner and
//              we will work on the OSX version for now").
// 2026-12-04 - 0.2.0: allow-part, lmp-cs08 (Chris: "restarts the server only when
//              nobody is online (otherwise it says who is)"): the client-count marks,
//              the wait for them and the restart. Output marks only from lines that
//              start as the server's own ("[HH:mm:ss][Level]: "), for their level:
//              before, a chat line holding "[Fatal]: Error ..." was taken as the
//              server's and could make the runner kill it. The two marks that end a
//              server only while it starts (and, for the main thread, while it
//              closes).
//-------------------------------------------------------------------------------------/
