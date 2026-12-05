//=====================================================================================\
// Project: LunaMultiplayer (fork)
//    Repo: LunaMultiplayer
//    File: LmpRustRunner/src/backup.rs
// Version: 0.2.0
// Changed: 2026-12-04 07:42:56 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   The copy of the universe made before the server starts: DATA/Universe is copied to
//   DATA/backups/runner-<local time>/Universe, then the oldest runner-* copies beyond
//   --backup-keep are removed. A copy is first written under a hidden .partial name
//   and renamed when complete, so a half-made copy is never counted or kept. Folders
//   in backups/ that do not start with "runner-" are never touched: other copies (made
//   by hand, or by an earlier tool) stay as they are.
//   A file about to be changed (allow-part's Config/LMPModControl.xml) is copied to
//   DATA/backups/<name>-<local time>-<why>.<ext> the same way (backup_file). These
//   copies are files, not runner-* folders, so they are never removed.
//   FORK: lmp-cs05 -- CustomCodeDoc/change-sets/lmp-cs05-rust-runner.md
//   FORK: lmp-cs08 -- CustomCodeDoc/change-sets/lmp-cs08-allow-part.md
//-------------------------------------------------------------------------------------/
use std::fs;
use std::io;
use std::path::{Path, PathBuf};

/// The start of every copy's folder name; only these are ever removed.
const PREFIX: &str = "runner-";

/// Copies DATA/Universe into DATA/backups/runner-<stamp>/ and removes the oldest runner-*
/// copies beyond keep. Returns the new copy's folder, or None when nothing was copied.
pub fn backup_universe(data_dir: &Path, keep: usize, stamp: &str) -> io::Result<Option<PathBuf>> {
    let universe = data_dir.join("Universe");
    if keep == 0 || !universe.is_dir() {
        return Ok(None);
    }
    let backups = data_dir.join("backups");
    fs::create_dir_all(&backups)?;

    let mut name = format!("{PREFIX}{stamp}");
    let mut n = 1;
    while backups.join(&name).exists() {
        name = format!("{PREFIX}{stamp}-{n}");
        n += 1;
    }
    let partial = backups.join(format!(".{name}.partial"));
    let done = backups.join(&name);

    if let Err(e) = copy_dir(&universe, &partial.join("Universe")) {
        let _ = fs::remove_dir_all(&partial);
        return Err(e);
    }
    fs::rename(&partial, &done)?;
    prune(&backups, keep)?;
    Ok(Some(done))
}

/// Copies one file into DATA/backups/ before a change, as <name>-<stamp>-<why>.<ext>
/// (LMPModControl-20261204-163000-before-allow-part.xml), and returns the copy. Written under a
/// hidden .partial name first; never removed by prune.
pub fn backup_file(data_dir: &Path, file: &Path, why: &str, stamp: &str) -> io::Result<PathBuf> {
    let backups = data_dir.join("backups");
    fs::create_dir_all(&backups)?;
    let stem = file
        .file_stem()
        .map(|s| s.to_string_lossy().into_owned())
        .unwrap_or_else(|| "file".into());
    let ext = file
        .extension()
        .map(|e| format!(".{}", e.to_string_lossy()))
        .unwrap_or_default();
    let mut name = format!("{stem}-{stamp}-{why}{ext}");
    let mut n = 1;
    while backups.join(&name).exists() {
        name = format!("{stem}-{stamp}-{n}-{why}{ext}");
        n += 1;
    }
    let partial = backups.join(format!(".{name}.partial"));
    let done = backups.join(&name);
    if let Err(e) = fs::copy(file, &partial).and_then(|_| fs::rename(&partial, &done)) {
        let _ = fs::remove_file(&partial);
        return Err(e);
    }
    Ok(done)
}

/// Copies a folder and everything in it; links and special files are left out.
fn copy_dir(from: &Path, to: &Path) -> io::Result<()> {
    fs::create_dir_all(to)?;
    for entry in fs::read_dir(from)? {
        let entry = entry?;
        let kind = entry.file_type()?;
        let target = to.join(entry.file_name());
        if kind.is_dir() {
            copy_dir(&entry.path(), &target)?;
        } else if kind.is_file() {
            fs::copy(entry.path(), &target)?;
        }
    }
    Ok(())
}

/// Removes the oldest runner-* folders in backups/ until keep are left; returns those removed.
pub fn prune(backups: &Path, keep: usize) -> io::Result<Vec<PathBuf>> {
    let mut copies: Vec<PathBuf> = fs::read_dir(backups)?
        .filter_map(Result::ok)
        .filter(|e| e.file_type().map(|t| t.is_dir()).unwrap_or(false))
        .filter(|e| e.file_name().to_string_lossy().starts_with(PREFIX))
        .map(|e| e.path())
        .collect();
    // The names hold the local time, YYYYMMDD-HHMMSS, so their order is their age.
    copies.sort();
    let mut removed = Vec::new();
    while copies.len() > keep {
        let oldest = copies.remove(0);
        fs::remove_dir_all(&oldest)?;
        removed.push(oldest);
    }
    Ok(removed)
}

#[cfg(test)]
mod tests {
    use super::*;

    /// A fresh folder for one test, removed first if an earlier run left it.
    fn scratch(name: &str) -> PathBuf {
        let dir =
            std::env::temp_dir().join(format!("lmp-runner-test-{}-{name}", std::process::id()));
        let _ = fs::remove_dir_all(&dir);
        fs::create_dir_all(&dir).unwrap();
        dir
    }

    #[test]
    fn copies_the_universe_and_keeps_the_newest() {
        let data = scratch("copy");
        fs::create_dir_all(data.join("Universe/Vessels")).unwrap();
        fs::write(data.join("Universe/Vessels/a.txt"), "vessel").unwrap();
        fs::create_dir_all(data.join("backups/universe-by-hand")).unwrap();

        for stamp in ["20261204-100000", "20261204-110000", "20261204-120000"] {
            backup_universe(&data, 2, stamp).unwrap();
        }
        let copy = backup_universe(&data, 2, "20261204-120000")
            .unwrap()
            .unwrap();
        assert!(copy.ends_with("runner-20261204-120000-1"));
        assert_eq!(
            fs::read_to_string(copy.join("Universe/Vessels/a.txt")).unwrap(),
            "vessel"
        );

        let mut names: Vec<String> = fs::read_dir(data.join("backups"))
            .unwrap()
            .map(|e| e.unwrap().file_name().to_string_lossy().into_owned())
            .collect();
        names.sort();
        assert_eq!(
            names,
            [
                "runner-20261204-120000",
                "runner-20261204-120000-1",
                "universe-by-hand"
            ]
        );
        fs::remove_dir_all(&data).unwrap();
    }

    #[test]
    fn copies_a_file_before_a_change() {
        let data = scratch("file");
        fs::create_dir_all(data.join("Config")).unwrap();
        let file = data.join("Config/LMPModControl.xml");
        fs::write(&file, "<x/>").unwrap();
        let first = backup_file(&data, &file, "before-allow-part", "20261204-100000").unwrap();
        let second = backup_file(&data, &file, "before-allow-part", "20261204-100000").unwrap();
        assert!(first.ends_with("backups/LMPModControl-20261204-100000-before-allow-part.xml"));
        assert!(second.ends_with("backups/LMPModControl-20261204-100000-1-before-allow-part.xml"));
        assert_eq!(fs::read_to_string(&second).unwrap(), "<x/>");
        // prune keeps them: they are not runner-* folders.
        prune(&data.join("backups"), 0).unwrap();
        assert!(first.exists() && second.exists());
        fs::remove_dir_all(&data).unwrap();
    }

    #[test]
    fn nothing_to_copy() {
        let data = scratch("empty");
        assert!(backup_universe(&data, 5, "20261204-100000")
            .unwrap()
            .is_none());
        fs::create_dir_all(data.join("Universe")).unwrap();
        assert!(backup_universe(&data, 0, "20261204-100000")
            .unwrap()
            .is_none());
        assert!(!data.join("backups").exists());
        fs::remove_dir_all(&data).unwrap();
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-04 - 0.1.0: First version (Chris: "Can you make a cs for a rust runner and
//              we will work on the OSX version for now").
// 2026-12-04 - 0.2.0: backup_file, the copy of a file before a change, for lmp-cs08's
//              allow-part (Chris: "backs up LMPModControl.xml, adds the parts").
//-------------------------------------------------------------------------------------/
