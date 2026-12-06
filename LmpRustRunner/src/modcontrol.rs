//=====================================================================================\
// Project: LunaMultiplayer (fork)
//    Repo: LunaMultiplayer
//    File: LmpRustRunner/src/modcontrol.rs
// Version: 0.1.0
// Changed: 2026-12-04 07:42:56 PM PST
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// Notes:
//   `lmp-runner allow-part`: adds part names to the server's mod control file,
//   DATA/Config/LMPModControl.xml, which the server reads only when it starts
//   (MainServer.cs, LoadSettingsAndGroups; when GeneralSettings' ModControl is on,
//   the default). A part not in its <AllowedParts> is refused in a vessel.
//   The file is edited as text, not parsed as XML (the runner has one dependency,
//   libc, and keeps it so):
//   - exactly one "<AllowedParts>" and a "</AllowedParts>" after it, else refused;
//   - a name counts as listed only as "<string>name</string>" exactly, outside a
//     comment (the server takes the text between the tags as it is);
//   - new names go right after "<AllowedParts>", one per line, with the indent of
//     the first listed name (else the tag's indent and two spaces), the file's line
//     ending (LF or CRLF) and its byte-order mark, if it has one; nothing else in
//     the file changes;
//   - the file must be UTF-8 (the server writes it so); UTF-16 is refused.
//   Before a change the file is copied into DATA/backups/ (backup.rs); the new text
//   is written beside it under a hidden name and renamed over it, so the server never
//   finds half a file. When every name is listed already, nothing is written.
//   Part names: letters, digits, '.', '_' and '-' (KSP's part names), at most 128;
//   not '-' first, so that a name is never taken for an option.
//   FORK: lmp-cs08 -- CustomCodeDoc/change-sets/lmp-cs08-allow-part.md
//-------------------------------------------------------------------------------------/
#[cfg(unix)]
use std::fs;
#[cfg(unix)]
use std::io::{self, Write};
#[cfg(unix)]
use std::os::unix::fs::{MetadataExt, OpenOptionsExt, PermissionsExt};
#[cfg(unix)]
use std::path::{Path, PathBuf};

/// The mod control file, in the data folder.
pub const FILE: &str = "Config/LMPModControl.xml";

/// The longest part name accepted.
pub const MAX_NAME: usize = 128;

const OPEN: &str = "<AllowedParts>";
const CLOSE: &str = "</AllowedParts>";
const BOM: &[u8] = b"\xEF\xBB\xBF";

/// Whether a name can be a KSP part's name: letters, digits, '.', '_' and '-' (not first, so
/// that a name is never taken for an option).
pub fn valid_part_name(name: &str) -> bool {
    (1..=MAX_NAME).contains(&name.len())
        && !name.starts_with('-')
        && name
            .bytes()
            .all(|b| b.is_ascii_alphanumeric() || matches!(b, b'.' | b'_' | b'-'))
}

/// Checks a list of part names; returns them in their order, each once.
pub fn check_part_names<S: AsRef<str>>(names: &[S]) -> Result<Vec<String>, String> {
    if names.is_empty() {
        return Err("allow-part needs at least one part name".into());
    }
    let mut out: Vec<String> = Vec::new();
    for name in names {
        let name = name.as_ref();
        if !valid_part_name(name) {
            return Err(format!(
                "{name:?} is not a part name (letters, digits, '.', '_' and '-', not first; at most \
                 {MAX_NAME})"
            ));
        }
        if !out.iter().any(|n| n == name) {
            out.push(name.to_string());
        }
    }
    Ok(out)
}

/// What adding names to the file's text gives.
#[derive(Debug, PartialEq, Eq)]
pub struct Edit {
    /// The file's new bytes; the old ones when nothing was added.
    pub bytes: Vec<u8>,
    /// The names put in, in the order given.
    pub added: Vec<String>,
    /// The names that were listed already.
    pub present: Vec<String>,
}

/// Where <AllowedParts> is in the text, and the names it lists.
struct Section {
    /// Where "<AllowedParts>" starts.
    open_at: usize,
    /// Just after "<AllowedParts>".
    start: usize,
    /// Where "</AllowedParts>" starts.
    end: usize,
    names: Vec<String>,
}

/// Finds the one <AllowedParts> section in the text.
fn find_section(text: &str) -> Result<Section, String> {
    let opens: Vec<usize> = text.match_indices(OPEN).map(|(at, _)| at).collect();
    let open_at = match opens.as_slice() {
        [at] => *at,
        [] if text.contains("<AllowedParts") => return Err(
            "its <AllowedParts> is in a form this does not edit (empty, as <AllowedParts/>, or \
                 with attributes)"
                .into(),
        ),
        [] => return Err("it has no <AllowedParts> section".into()),
        more => {
            return Err(format!(
                "\"<AllowedParts>\" appears {} times in it (a copy in a comment?)",
                more.len()
            ))
        }
    };
    let start = open_at + OPEN.len();
    let end = text[start..]
        .find(CLOSE)
        .map(|at| start + at)
        .ok_or("its <AllowedParts> is never closed")?;
    let names = listed_names(&text[start..end])
        .ok_or("a comment inside its <AllowedParts> is never closed")?;
    Ok(Section {
        open_at,
        start,
        end,
        names,
    })
}

/// The text without its comments; None when a comment is never closed.
fn strip_comments(text: &str) -> Option<String> {
    let mut out = String::with_capacity(text.len());
    let mut rest = text;
    while let Some(at) = rest.find("<!--") {
        out.push_str(&rest[..at]);
        let after = &rest[at + 4..];
        let end = after.find("-->")?;
        rest = &after[end + 3..];
    }
    out.push_str(rest);
    Some(out)
}

/// The names a section lists as "<string>name</string>", outside comments, exactly as written.
fn listed_names(section: &str) -> Option<Vec<String>> {
    let text = strip_comments(section)?;
    let mut names = Vec::new();
    let mut rest = text.as_str();
    while let Some(at) = rest.find("<string>") {
        let after = &rest[at + "<string>".len()..];
        let Some(end) = after.find("</string>") else {
            break;
        };
        names.push(after[..end].to_string());
        rest = &after[end + "</string>".len()..];
    }
    Some(names)
}

/// Adds the names (checked, each once) to the <AllowedParts> of the file's bytes. Keeps the
/// byte-order mark, the line ending and the indent; changes nothing else.
pub fn add_allowed_parts(original: &[u8], names: &[String]) -> Result<Edit, String> {
    let (bom, body) = match original.strip_prefix(BOM) {
        Some(rest) => (true, rest),
        None => (false, original),
    };
    if body.starts_with(b"\xFF\xFE") || body.starts_with(b"\xFE\xFF") {
        return Err("it is UTF-16; only UTF-8 is handled".into());
    }
    let text = std::str::from_utf8(body).map_err(|_| "it is not UTF-8 text".to_string())?;
    let section = find_section(text)?;

    let (present, added): (Vec<String>, Vec<String>) = names
        .iter()
        .cloned()
        .partition(|name| section.names.contains(name));
    if added.is_empty() {
        return Ok(Edit {
            bytes: original.to_vec(),
            added,
            present,
        });
    }

    // The line ending of the tag's line (else the file's first), and the indents.
    let eol = match text[section.start..].find('\n') {
        Some(i) if i > 0 && text.as_bytes()[section.start + i - 1] == b'\r' => "\r\n",
        Some(_) => "\n",
        None if text.contains("\r\n") => "\r\n",
        None => "\n",
    };
    let line_start = text[..section.open_at].rfind('\n').map_or(0, |i| i + 1);
    let lead = &text[line_start..section.open_at];
    let tag_indent = if lead.trim().is_empty() { lead } else { "" };
    let inner = &text[section.start..section.end];
    let entry_indent = inner
        .lines()
        .find_map(|line| {
            let trimmed = line.trim_start();
            trimmed
                .starts_with("<string>")
                .then(|| line[..line.len() - trimmed.len()].to_string())
        })
        .unwrap_or_else(|| {
            let step = if tag_indent.contains('\t') {
                "\t"
            } else {
                "  "
            };
            format!("{tag_indent}{step}")
        });

    let mut insert = String::new();
    for name in &added {
        insert.push_str(eol);
        insert.push_str(&entry_indent);
        insert.push_str("<string>");
        insert.push_str(name);
        insert.push_str("</string>");
    }
    // "<AllowedParts></AllowedParts>" (the server's form of an empty list): the end tag goes
    // on a line of its own, under the start tag.
    let resume = if inner.trim().is_empty() && !inner.contains('\n') {
        insert.push_str(eol);
        insert.push_str(tag_indent);
        section.end
    } else {
        section.start
    };

    let mut new_text = String::with_capacity(text.len() + insert.len());
    new_text.push_str(&text[..section.start]);
    new_text.push_str(&insert);
    new_text.push_str(&text[resume..]);

    // The result read back as the server would see it: one section, every name in it.
    let check = find_section(&new_text)
        .map_err(|e| format!("the edit did not come out as expected ({e})"))?;
    if names.iter().any(|name| !check.names.contains(name)) {
        return Err("the edit did not come out as expected (a name is missing)".into());
    }

    let mut bytes = Vec::with_capacity(new_text.len() + BOM.len());
    if bom {
        bytes.extend_from_slice(BOM);
    }
    bytes.extend_from_slice(new_text.as_bytes());
    Ok(Edit {
        bytes,
        added,
        present,
    })
}

/// What allow_parts did to the file.
#[cfg(unix)]
#[derive(Debug)]
pub struct Done {
    pub added: Vec<String>,
    pub present: Vec<String>,
    /// The copy made before the change; None when nothing was changed.
    pub backup: Option<PathBuf>,
}

/// Adds the names (checked, each once) to DATA/Config/LMPModControl.xml: the file is copied into
/// DATA/backups/ first, then the new text is written beside it and renamed over it. Nothing is
/// written when every name is listed already. An error means the file was not changed.
#[cfg(unix)]
pub fn allow_parts(data_dir: &Path, names: &[String], stamp: &str) -> Result<Done, String> {
    let path = data_dir.join(FILE);
    let meta = match fs::symlink_metadata(&path) {
        Ok(meta) => meta,
        Err(e) if e.kind() == io::ErrorKind::NotFound => {
            return Err(format!(
                "{FILE} is not in the data folder (the server writes it at its first start); \
                 nothing changed"
            ))
        }
        Err(e) => return Err(format!("cannot read {FILE} ({e}); nothing changed")),
    };
    if !meta.is_file() {
        return Err(format!(
            "{FILE} is not a plain file (a link?); change it by hand; nothing changed"
        ));
    }
    let original =
        fs::read(&path).map_err(|e| format!("cannot read {FILE} ({e}); nothing changed"))?;
    let edit =
        add_allowed_parts(&original, names).map_err(|e| format!("{FILE}: {e}; nothing changed"))?;
    if edit.added.is_empty() {
        return Ok(Done {
            added: edit.added,
            present: edit.present,
            backup: None,
        });
    }
    let backup = crate::backup::backup_file(data_dir, &path, "before-allow-part", stamp)
        .map_err(|e| format!("cannot copy {FILE} into backups/ ({e}); nothing changed"))?;
    write_atomically(&path, &edit.bytes, &meta)
        .map_err(|e| format!("cannot write {FILE} ({e}); nothing changed"))?;
    Ok(Done {
        added: edit.added,
        present: edit.present,
        backup: Some(backup),
    })
}

/// Writes the bytes beside the file under a hidden name, with the file's owner and permissions,
/// and renames them over it. On an error the file is as it was.
#[cfg(unix)]
fn write_atomically(path: &Path, bytes: &[u8], was: &fs::Metadata) -> io::Result<()> {
    let dir = path
        .parent()
        .ok_or_else(|| io::Error::other("the file has no folder"))?;
    let name = path
        .file_name()
        .map(|n| n.to_string_lossy().into_owned())
        .unwrap_or_default();
    let temp = dir.join(format!(".{name}.allow-part.tmp"));
    let _ = fs::remove_file(&temp);
    let result = (|| {
        let mut file = fs::OpenOptions::new()
            .write(true)
            .create_new(true)
            .mode(0o600)
            .open(&temp)?;
        file.write_all(bytes)?;
        file.sync_all()?;
        drop(file);
        // Only root can give a file to another user; for anyone else the owner is already theirs.
        let _ = std::os::unix::fs::chown(&temp, Some(was.uid()), Some(was.gid()));
        fs::set_permissions(&temp, fs::Permissions::from_mode(was.mode() & 0o7777))?;
        fs::rename(&temp, path)
    })();
    match result {
        Ok(()) => {
            if let Ok(folder) = fs::File::open(dir) {
                let _ = folder.sync_all();
            }
            Ok(())
        }
        Err(e) => {
            let _ = fs::remove_file(&temp);
            Err(e)
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn names(list: &[&str]) -> Vec<String> {
        list.iter().map(|s| s.to_string()).collect()
    }

    /// The start of a file as the server writes it (LF, no byte-order mark).
    const LF: &str = "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n\
        <ModControlStructure xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\">\n  \
        <AllowNonListedPlugins>true</AllowNonListedPlugins>\n  \
        <AllowedParts>\n    \
        <string>aiBridgeComputer</string>\n    \
        <string>StandardCtrlSrf</string>\n  \
        </AllowedParts>\n  \
        <AllowedResources>\n    <string>LiquidFuel</string>\n  </AllowedResources>\n\
        </ModControlStructure>\n";

    #[test]
    fn part_names() {
        for good in ["mk1pod", "Mark1-2Pod", "liquidEngine3.v2", "a_b", "X"] {
            assert!(valid_part_name(good), "{good}");
        }
        let long = "a".repeat(MAX_NAME + 1);
        for bad in [
            "",
            "a b",
            "a/b",
            "<x>",
            "a&b",
            "na\u{ef}ve",
            "a\nb",
            "-x",
            long.as_str(),
        ] {
            assert!(!valid_part_name(bad), "{bad:?}");
        }
        assert_eq!(
            check_part_names(&["b", "a", "b"]).unwrap(),
            names(&["b", "a"])
        );
        assert!(check_part_names::<&str>(&[]).is_err());
        assert!(check_part_names(&["ok", "not ok"]).is_err());
    }

    #[test]
    fn adds_after_the_start_tag() {
        let edit = add_allowed_parts(LF.as_bytes(), &names(&["newPart", "other.v2"])).unwrap();
        assert_eq!(edit.added, names(&["newPart", "other.v2"]));
        assert!(edit.present.is_empty());
        let want = LF.replace(
            "  <AllowedParts>\n",
            "  <AllowedParts>\n    <string>newPart</string>\n    <string>other.v2</string>\n",
        );
        assert_eq!(String::from_utf8(edit.bytes).unwrap(), want);
    }

    #[test]
    fn already_listed_changes_nothing() {
        let edit = add_allowed_parts(
            LF.as_bytes(),
            &names(&["StandardCtrlSrf", "aiBridgeComputer"]),
        )
        .unwrap();
        assert!(edit.added.is_empty());
        assert_eq!(
            edit.present,
            names(&["StandardCtrlSrf", "aiBridgeComputer"])
        );
        assert_eq!(edit.bytes, LF.as_bytes());
        // Some new, some there: only the new go in.
        let edit = add_allowed_parts(LF.as_bytes(), &names(&["StandardCtrlSrf", "n1"])).unwrap();
        assert_eq!(edit.added, names(&["n1"]));
        assert_eq!(edit.present, names(&["StandardCtrlSrf"]));
    }

    #[test]
    fn exact_match_only() {
        // A name elsewhere (resources), in a comment, with spaces or another case is not listed.
        let text = LF.replace(
            "    <string>StandardCtrlSrf</string>\n",
            "    <!-- <string>commented</string> -->\n    <string> spaced </string>\n",
        );
        let edit = add_allowed_parts(
            text.as_bytes(),
            &names(&["LiquidFuel", "commented", "spaced", "aibridgecomputer"]),
        )
        .unwrap();
        assert_eq!(
            edit.added,
            names(&["LiquidFuel", "commented", "spaced", "aibridgecomputer"])
        );
    }

    #[test]
    fn keeps_the_byte_order_mark_and_crlf() {
        let crlf = LF.replace('\n', "\r\n");
        let mut original = BOM.to_vec();
        original.extend_from_slice(crlf.as_bytes());
        let edit = add_allowed_parts(&original, &names(&["newPart"])).unwrap();
        assert!(edit.bytes.starts_with(BOM));
        let text = String::from_utf8(edit.bytes[BOM.len()..].to_vec()).unwrap();
        assert_eq!(
            text,
            crlf.replace(
                "  <AllowedParts>\r\n",
                "  <AllowedParts>\r\n    <string>newPart</string>\r\n"
            )
        );
        assert_eq!(text.matches('\n').count(), text.matches("\r\n").count());
        // No mark stays no mark.
        let edit = add_allowed_parts(LF.as_bytes(), &names(&["newPart"])).unwrap();
        assert!(!edit.bytes.starts_with(BOM));
    }

    #[test]
    fn an_empty_list() {
        let text = "<M>\n\t<AllowedParts></AllowedParts>\n</M>\n";
        let edit = add_allowed_parts(text.as_bytes(), &names(&["a"])).unwrap();
        assert_eq!(
            String::from_utf8(edit.bytes).unwrap(),
            "<M>\n\t<AllowedParts>\n\t\t<string>a</string>\n\t</AllowedParts>\n</M>\n"
        );
        let text = "<M>\n  <AllowedParts>\n  </AllowedParts>\n</M>\n";
        let edit = add_allowed_parts(text.as_bytes(), &names(&["a"])).unwrap();
        assert_eq!(
            String::from_utf8(edit.bytes).unwrap(),
            "<M>\n  <AllowedParts>\n    <string>a</string>\n  </AllowedParts>\n</M>\n"
        );
    }

    #[test]
    fn refuses_what_it_cannot_edit() {
        let one = names(&["a"]);
        let missing = LF.replace("AllowedParts", "SomethingElse");
        assert!(add_allowed_parts(missing.as_bytes(), &one)
            .unwrap_err()
            .contains("no <AllowedParts>"));
        let short = "<M>\n  <AllowedParts />\n</M>\n";
        assert!(add_allowed_parts(short.as_bytes(), &one)
            .unwrap_err()
            .contains("form"));
        let twice = LF.replace(
            "<AllowedResources>",
            "<!-- <AllowedParts> --><AllowedResources>",
        );
        assert!(add_allowed_parts(twice.as_bytes(), &one)
            .unwrap_err()
            .contains("2 times"));
        let open = LF.replace("</AllowedParts>", "</Allowed>");
        assert!(add_allowed_parts(open.as_bytes(), &one)
            .unwrap_err()
            .contains("never closed"));
        let comment = LF.replace("<string>StandardCtrlSrf", "<!-- <string>StandardCtrlSrf");
        assert!(add_allowed_parts(comment.as_bytes(), &one)
            .unwrap_err()
            .contains("comment"));
        assert!(add_allowed_parts(b"\xFF\xFE<\x00", &one)
            .unwrap_err()
            .contains("UTF-16"));
        assert!(
            add_allowed_parts(b"<AllowedParts>\xC3</AllowedParts>", &one)
                .unwrap_err()
                .contains("UTF-8")
        );
    }

    /// A fresh data folder for one test, removed first if an earlier run left it.
    #[cfg(unix)]
    fn scratch(name: &str) -> PathBuf {
        let dir = std::env::temp_dir().join(format!(
            "lmp-runner-test-{}-modcontrol-{name}",
            std::process::id()
        ));
        let _ = fs::remove_dir_all(&dir);
        fs::create_dir_all(dir.join("Config")).unwrap();
        dir
    }

    #[cfg(unix)]
    #[test]
    fn the_file_backed_up_and_replaced() {
        let data = scratch("file");
        let file = data.join(FILE);
        fs::write(&file, LF).unwrap();
        fs::set_permissions(&file, fs::Permissions::from_mode(0o640)).unwrap();

        let done = allow_parts(&data, &names(&["newPart"]), "20261204-120000").unwrap();
        assert_eq!(done.added, names(&["newPart"]));
        let backup = done.backup.unwrap();
        assert!(backup.ends_with("backups/LMPModControl-20261204-120000-before-allow-part.xml"));
        assert_eq!(fs::read_to_string(&backup).unwrap(), LF);
        assert!(fs::read_to_string(&file)
            .unwrap()
            .contains("<AllowedParts>\n    <string>newPart</string>\n"));
        assert_eq!(fs::metadata(&file).unwrap().mode() & 0o777, 0o640);
        assert!(!data
            .join("Config/.LMPModControl.xml.allow-part.tmp")
            .exists());

        // Again: nothing to do, nothing written, no second copy.
        let done = allow_parts(&data, &names(&["newPart"]), "20261204-120001").unwrap();
        assert!(done.added.is_empty() && done.backup.is_none());
        assert_eq!(fs::read_dir(data.join("backups")).unwrap().count(), 1);

        // A file that cannot be edited is left alone, and no copy is made.
        fs::write(&file, "<M/>").unwrap();
        assert!(allow_parts(&data, &names(&["x"]), "20261204-120002").is_err());
        assert_eq!(fs::read_to_string(&file).unwrap(), "<M/>");
        assert_eq!(fs::read_dir(data.join("backups")).unwrap().count(), 1);

        fs::remove_file(&file).unwrap();
        assert!(allow_parts(&data, &names(&["x"]), "20261204-120003")
            .unwrap_err()
            .contains("first start"));
        fs::remove_dir_all(&data).unwrap();
    }
}
//=====================================================================================\
// Change Log (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-04 - 0.1.0: First version, lmp-cs08 (Chris: "'lmp-runner allow-part
//              <name>...' backs up LMPModControl.xml, adds the parts, and restarts
//              the server only when nobody is online").
//-------------------------------------------------------------------------------------/
