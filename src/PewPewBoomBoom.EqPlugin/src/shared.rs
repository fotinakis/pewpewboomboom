//! Opens the memory that the app and the plug-in share. It is a small file next to the plug-in, because Windows'
//! audio engine may not create named memory.
use crate::link::{FILE, Link};
use crate::windows::{CloseHandle, CreateFileMappingW, MapViewOfFile, VirtualLock};
use std::fs::File;
use std::os::windows::io::AsRawHandle;
use std::path::{Path, PathBuf};
use std::ptr::null_mut;
use std::sync::OnceLock;

const PAGE_READWRITE: u32 = 4;
const READ_AND_WRITE: u32 = 2 | 4;

/// Below Program Files, where only an administrator can replace what Windows' audio engine loads.
fn folder() -> PathBuf {
    PathBuf::from(std::env::var_os("ProgramFiles").unwrap_or(r"C:\Program Files".into())).join("PewPewBoomBoom")
}

/// The memory stays open for as long as the audio engine runs. None when the installer hasn't made it.
pub fn link() -> Option<&'static Link> {
    static LINK: OnceLock<Option<&'static Link>> = OnceLock::new();
    *LINK.get_or_init(|| open(&folder().join(FILE)))
}

fn open(path: &Path) -> Option<&'static Link> {
    let file = File::options().read(true).write(true).open(path).ok()?;
    let size = size_of::<Link>();
    if file.metadata().ok()?.len() < size as u64 {
        return None;
    }
    // SAFETY: the file is at least as big as the view, which is never closed. Everything in it is atomic, and any bits are a valid number.
    unsafe {
        let mapping = CreateFileMappingW(file.as_raw_handle(), null_mut(), PAGE_READWRITE, 0, 0, null_mut());
        if mapping.is_null() {
            return None;
        }
        let view = MapViewOfFile(mapping, READ_AND_WRITE, 0, 0, size);
        CloseHandle(mapping);
        if view.is_null() {
            return None;
        }
        // The audio thread must not wait for the disk. Without this it still works, only with a small risk.
        VirtualLock(view, size);
        Some(&*view.cast::<Link>())
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::sync::atomic::Ordering::Relaxed;

    #[test]
    fn both_sides_see_the_same_memory() {
        let path = std::env::temp_dir().join(format!("ppbb-link-{}", std::process::id()));
        // An earlier run with the same process id may have left one: shared memory keeps its file until the process ends.
        let _ = std::fs::remove_file(&path);
        assert!(open(&path).is_none(), "no file");
        std::fs::write(&path, [0; 100]).unwrap();
        assert!(open(&path).is_none(), "too small");
        std::fs::write(&path, vec![0; size_of::<Link>()]).unwrap();
        let (a, b) = (open(&path).unwrap(), open(&path).unwrap());
        a.fallback.store(3, Relaxed);
        assert_eq!(b.fallback.load(Relaxed), 3);
    }
}
