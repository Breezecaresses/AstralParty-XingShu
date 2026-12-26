use crate::domain::error::{HubError, HubResult};
use sha2::{Digest, Sha256};
use std::fs::File;
use std::io::{ErrorKind, Read};
use std::path::Path;

pub fn compute_sha256_bytes(bytes: &[u8]) -> String {
    let mut hasher = Sha256::new();
    hasher.update(bytes);
    hex::encode(hasher.finalize())
}

/// Always hash the file opened for this verification. Atomic replacements
/// can preserve both size and mtime, even on a local filesystem. UI callers
/// that need the same result should share one scan, never a prior verdict.
pub fn compute_file_sha256<P: AsRef<Path>>(path: P) -> HubResult<String> {
    let mut file = File::open(path).map_err(|e| {
        HubError::new(
            "FILE_READ_ERROR",
            format!("Failed to open file for SHA256 computation: {e}"),
            "SECURITY",
        )
    })?;
    let mut hasher = Sha256::new();
    let mut buffer = [0u8; 64 * 1024];
    loop {
        match file.read(&mut buffer) {
            Ok(0) => break,
            Ok(count) => hasher.update(&buffer[..count]),
            Err(e) if e.kind() == ErrorKind::Interrupted => continue,
            Err(e) => {
                return Err(HubError::new(
                    "FILE_READ_ERROR",
                    format!("Failed to read stream for SHA256 computation: {e}"),
                    "SECURITY",
                ));
            }
        }
    }
    Ok(hex::encode(hasher.finalize()))
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn file_sha256_detects_equal_length_edits_with_unchanged_timestamps() {
        let dir = tempfile::tempdir().unwrap();
        let file = dir.path().join("record.json");
        std::fs::write(&file, b"installed").unwrap();
        let stamp = file.metadata().unwrap().modified().unwrap();
        assert_eq!(
            compute_file_sha256(&file).unwrap(),
            compute_sha256_bytes(b"installed")
        );

        std::fs::write(&file, b"unrelated").unwrap();
        File::options()
            .write(true)
            .open(&file)
            .unwrap()
            .set_modified(stamp)
            .unwrap();
        assert_eq!(file.metadata().unwrap().modified().unwrap(), stamp);
        assert_eq!(
            compute_file_sha256(&file).unwrap(),
            compute_sha256_bytes(b"unrelated")
        );
    }

    #[test]
    fn file_sha256_is_stable_and_tracks_length_changes() {
        let dir = tempfile::tempdir().unwrap();
        let file = dir.path().join("sample.bin");
        std::fs::write(&file, b"astral-first-payload").unwrap();

        let h1 = compute_file_sha256(&file).unwrap();
        assert_eq!(h1, compute_sha256_bytes(b"astral-first-payload"));

        let h2 = compute_file_sha256(&file).unwrap();
        assert_eq!(h2, h1);

        std::fs::write(&file, b"astral-updated-payload-v2").unwrap();
        let h3 = compute_file_sha256(&file).unwrap();
        assert_ne!(h3, h1);
        assert_eq!(h3, compute_sha256_bytes(b"astral-updated-payload-v2"));
    }
}
