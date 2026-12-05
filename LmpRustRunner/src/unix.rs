//=====================================================================================\
// Project: LunaMultiplayer (fork)
//    Repo: LunaMultiplayer
//    File: LmpRustRunner/src/unix.rs
// Version: 0.1.0
// Changed: 2026-12-04 04:08:25 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   The few calls into the system that Rust's standard library does not offer, each
//   wrapped in a safe function: waiting for stop signals, sending the server its
//   Ctrl+C, asking who is on the other end of the control socket, and the local time.
//   Signals: run() blocks SIGTERM, SIGINT and SIGHUP before it starts any thread, and
//   one thread takes them with sigwait, so no signal handler runs at an odd moment.
//   The server must not inherit that block (it would never see Ctrl+C), and Rust's
//   spawning does not clear it (checked on macOS with Rust 1.92): the server's process
//   clears its mask and ignored signals itself, before exec (reset_signals_for_child).
//   FORK: lmp-cs05 -- CustomCodeDoc/change-sets/lmp-cs05-rust-runner.md
//-------------------------------------------------------------------------------------/
use std::io;
use std::os::unix::io::RawFd;

/// The signals the runner takes as "stop": SIGTERM (launchd, systemd, docker stop),
/// SIGINT (Ctrl+C) and SIGHUP (the terminal was closed).
const STOP_SIGNALS: [libc::c_int; 3] = [libc::SIGTERM, libc::SIGINT, libc::SIGHUP];

/// Builds the set of stop signals.
fn stop_set() -> libc::sigset_t {
    // SAFETY: sigemptyset and sigaddset only write into the set we own.
    unsafe {
        let mut set: libc::sigset_t = std::mem::zeroed();
        libc::sigemptyset(&mut set);
        for signal in STOP_SIGNALS {
            libc::sigaddset(&mut set, signal);
        }
        set
    }
}

/// Blocks the stop signals in this thread and in every thread started after it, then sets
/// their action back to the default: a shell starts a background job with SIGINT ignored, and
/// an ignored signal may be thrown away before sigwait sees it. Blocked, the default action
/// never runs.
pub fn block_stop_signals() -> io::Result<()> {
    let set = stop_set();
    // SAFETY: a valid set, and a null pointer for the old mask, which we do not need.
    let rc = unsafe { libc::pthread_sigmask(libc::SIG_BLOCK, &set, std::ptr::null_mut()) };
    if rc != 0 {
        return Err(io::Error::from_raw_os_error(rc));
    }
    for signal in STOP_SIGNALS {
        // SAFETY: setting a standard signal's action to the default.
        unsafe { libc::signal(signal, libc::SIG_DFL) };
    }
    Ok(())
}

/// In the server's process, just before it starts: no blocked signals, and the default action
/// for SIGINT, SIGTERM, SIGHUP and SIGQUIT. Otherwise it would inherit the runner's block on the
/// stop signals, or an ignored SIGINT from a shell's background job (.NET keeps a signal ignored
/// that it started with ignored), and a stop could never reach it.
pub fn reset_signals_for_child() -> io::Result<()> {
    // SAFETY: sigemptyset and sigprocmask are async-signal-safe (POSIX) and use only our set.
    unsafe {
        let mut empty: libc::sigset_t = std::mem::zeroed();
        libc::sigemptyset(&mut empty);
        if libc::sigprocmask(libc::SIG_SETMASK, &empty, std::ptr::null_mut()) != 0 {
            return Err(io::Error::last_os_error());
        }
    }
    for signal in [libc::SIGINT, libc::SIGTERM, libc::SIGHUP, libc::SIGQUIT] {
        // SAFETY: signal() is async-signal-safe (POSIX), so it may run between fork and exec.
        if unsafe { libc::signal(signal, libc::SIG_DFL) } == libc::SIG_ERR {
            return Err(io::Error::last_os_error());
        }
    }
    Ok(())
}

/// Waits for the next stop signal and returns its number.
pub fn wait_for_stop_signal() -> io::Result<libc::c_int> {
    let set = stop_set();
    let mut signal: libc::c_int = 0;
    // SAFETY: a valid set and a valid place for the answer.
    let rc = unsafe { libc::sigwait(&set, &mut signal) };
    if rc != 0 {
        return Err(io::Error::from_raw_os_error(rc));
    }
    Ok(signal)
}

/// The usual name of a stop signal, for the log.
pub fn signal_name(signal: libc::c_int) -> &'static str {
    match signal {
        libc::SIGTERM => "SIGTERM",
        libc::SIGINT => "SIGINT",
        libc::SIGHUP => "SIGHUP",
        _ => "a signal",
    }
}

/// Sends SIGINT (what Ctrl+C sends) to one process.
pub fn send_sigint(pid: u32) -> io::Result<()> {
    // SAFETY: kill has no memory effects; a wrong pid only fails.
    let rc = unsafe { libc::kill(pid as libc::pid_t, libc::SIGINT) };
    if rc != 0 {
        return Err(io::Error::last_os_error());
    }
    Ok(())
}

/// Whether a process with this number exists (it may belong to another user).
pub fn process_exists(pid: u32) -> bool {
    // SAFETY: signal 0 only checks that the process exists.
    let rc = unsafe { libc::kill(pid as libc::pid_t, 0) };
    rc == 0 || io::Error::last_os_error().raw_os_error() == Some(libc::EPERM)
}

/// This process's effective user id.
pub fn effective_uid() -> u32 {
    // SAFETY: geteuid cannot fail.
    unsafe { libc::geteuid() }
}

#[cfg(any(
    target_os = "macos",
    target_os = "ios",
    target_os = "freebsd",
    target_os = "openbsd",
    target_os = "netbsd",
    target_os = "dragonfly"
))]
/// The user id of the process on the other end of a Unix socket.
pub fn peer_uid(fd: RawFd) -> io::Result<u32> {
    let mut uid: libc::uid_t = 0;
    let mut gid: libc::gid_t = 0;
    // SAFETY: fd is an open socket; uid and gid are valid places for the answer.
    let rc = unsafe { libc::getpeereid(fd, &mut uid, &mut gid) };
    if rc != 0 {
        return Err(io::Error::last_os_error());
    }
    Ok(uid)
}

#[cfg(any(target_os = "linux", target_os = "android"))]
/// The user id of the process on the other end of a Unix socket.
pub fn peer_uid(fd: RawFd) -> io::Result<u32> {
    // SAFETY: a zeroed ucred is a valid value, and len says its size.
    let mut cred: libc::ucred = unsafe { std::mem::zeroed() };
    let mut len = std::mem::size_of::<libc::ucred>() as libc::socklen_t;
    // SAFETY: fd is an open socket; cred and len describe a buffer we own.
    let rc = unsafe {
        libc::getsockopt(
            fd,
            libc::SOL_SOCKET,
            libc::SO_PEERCRED,
            &mut cred as *mut libc::ucred as *mut libc::c_void,
            &mut len,
        )
    };
    if rc != 0 {
        return Err(io::Error::last_os_error());
    }
    Ok(cred.uid)
}

#[cfg(not(any(
    target_os = "macos",
    target_os = "ios",
    target_os = "freebsd",
    target_os = "openbsd",
    target_os = "netbsd",
    target_os = "dragonfly",
    target_os = "linux",
    target_os = "android"
)))]
/// No way to check the caller here: every connection is refused.
pub fn peer_uid(_fd: RawFd) -> io::Result<u32> {
    Err(io::Error::new(
        io::ErrorKind::Unsupported,
        "cannot check the caller on this system",
    ))
}

/// The local time, formatted by strftime (e.g. "%Y%m%d-%H%M%S").
pub fn local_time(format: &str) -> String {
    let Ok(cformat) = std::ffi::CString::new(format) else {
        return String::new();
    };
    let mut buf = [0u8; 64];
    // SAFETY: time, localtime_r and strftime write only into the values and the buffer we own;
    // strftime is told the buffer's size and returns how much it wrote.
    let written = unsafe {
        let now = libc::time(std::ptr::null_mut());
        let mut tm: libc::tm = std::mem::zeroed();
        if libc::localtime_r(&now, &mut tm).is_null() {
            return String::new();
        }
        libc::strftime(
            buf.as_mut_ptr() as *mut libc::c_char,
            buf.len(),
            cformat.as_ptr(),
            &tm,
        )
    };
    String::from_utf8_lossy(&buf[..written]).into_owned()
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn local_time_formats() {
        let stamp = local_time("%Y%m%d-%H%M%S");
        assert_eq!(stamp.len(), 15, "{stamp}");
        assert_eq!(&stamp[8..9], "-");
    }

    #[test]
    fn this_process_exists() {
        assert!(process_exists(std::process::id()));
    }

    #[test]
    fn signal_names() {
        assert_eq!(signal_name(libc::SIGTERM), "SIGTERM");
        assert_eq!(signal_name(libc::SIGINT), "SIGINT");
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-04 - 0.1.0: First version (Chris: "Can you make a cs for a rust runner and
//              we will work on the OSX version for now").
//-------------------------------------------------------------------------------------/
