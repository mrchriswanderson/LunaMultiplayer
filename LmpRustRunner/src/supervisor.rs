//=====================================================================================\
// Project: LunaMultiplayer (fork)
//    Repo: LunaMultiplayer
//    File: LmpRustRunner/src/supervisor.rs
// Version: 0.1.0
// Changed: 2026-12-04 04:08:25 PM PST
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
//   FORK: lmp-cs05 -- CustomCodeDoc/change-sets/lmp-cs05-rust-runner.md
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

/// The lines of the server's output the supervisor acts on.
#[derive(Debug, PartialEq, Eq, Clone, Copy)]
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
}

/// Finds the mark in one line of the server's output (its format: "[HH:mm:ss][Fatal]: ...").
pub fn classify(line: &str) -> Option<Mark> {
    if line.contains("All systems up and running") {
        return Some(Mark::Ready);
    }
    let at = line.find("[Fatal]: ")?;
    let message = &line[at + "[Fatal]: ".len()..];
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
        let Some(server) = self.server.as_mut() else {
            return;
        };
        match mark {
            Mark::Ready => {
                server.ready = true;
                log("the server is up");
            }
            Mark::SettingsUnreadable => {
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
            Mark::MainThreadError => {
                log("the server's main thread failed; it will close once its console is closed");
                server.close_stdin_at = Some(Instant::now() + Duration::from_secs(1));
            }
            Mark::OtherFatal if !server.ready => {
                log("the server failed while starting; it will close once its console is closed");
                server.close_stdin_at = Some(Instant::now() + Duration::from_secs(1));
            }
            Mark::OtherFatal | Mark::ThreadError => {}
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn marks_in_the_servers_output() {
        assert_eq!(
            classify("[12:00:01][Normal]: All systems up and running. Poekhali!"),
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
            classify("[12:00:00][Normal]: Starting 'x' on Address :: Port 8800... "),
            None
        );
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
//-------------------------------------------------------------------------------------/
