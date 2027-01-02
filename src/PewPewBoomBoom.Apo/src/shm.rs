use std::ffi::c_void;
use std::mem::{offset_of, size_of};
use std::ptr;
use std::sync::atomic::{AtomicU32, AtomicU64, Ordering};

pub const EQ_SHM_MAGIC: u32 = 0x5042_4551; // "PBEQ"
pub const EQ_SHM_VERSION: u32 = 1;
pub const CHANNEL_COUNT: usize = 4;
pub const UNASSIGNED_CHANNEL: u32 = 0xFFFF_FFFF;
pub const MAX_BANDS: usize = 12;
pub const MAX_STREAMS: usize = 64;
pub const PEAK_BUCKETS: usize = 16;
pub const HEARTBEAT_TIMEOUT_MS: u64 = 3000;
pub const STREAM_STALE_MS: u64 = 5000;
pub const PEAK_BUCKET_MS: u64 = 50;

pub const DEFAULT_SHM_PATH: &str = r"C:\ProgramData\PewPewBoomBoom\ipc\eq-shm.bin";
pub const SHM_PATH_ENV: &str = "PEWPEWBOOMBOOM_EQ_SHM_PATH";

#[repr(C)]
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct EqBandWire {
    pub filter_type: u32,
    pub enabled: u32,
    pub freq_hz: f32,
    pub gain_db: f32,
    pub q: f32,
}

impl Default for EqBandWire {
    fn default() -> Self {
        Self {
            filter_type: 1,
            enabled: 0,
            freq_hz: 1000.0,
            gain_db: 0.0,
            q: 1.0,
        }
    }
}

#[repr(C)]
pub struct EqShmHeader {
    pub magic: u32,
    pub version: u32,
    pub heartbeat_ms: AtomicU64,
    pub global_enabled: AtomicU32,
    pub next_stream_id: AtomicU32,
    pub reserved: [u32; 10],
}

#[repr(C)]
pub struct EqChannelSlot {
    pub seq: AtomicU32,
    pub active: u32,
    pub band_count: u32,
    pub preamp_db: f32,
    pub bands: [EqBandWire; MAX_BANDS],
}

#[repr(C)]
pub struct EqStreamSlot {
    pub in_use: AtomicU32,
    pub stream_id: AtomicU32,
    pub last_process_ms: AtomicU64,
    pub endpoint_hash: AtomicU64,
    pub sample_rate: AtomicU32,
    pub channel_count: AtomicU32,
    pub assigned_channel: AtomicU32,
    pub pre_peak_bits: AtomicU32,
    pub post_peak_bits: AtomicU32,
    pub last_bucket_tick: AtomicU32,
    pub peak_history: [AtomicU32; PEAK_BUCKETS],
    pub reserved: [u32; 4],
}

#[repr(C)]
pub struct EqShmLayout {
    pub header: EqShmHeader,
    pub channels: [EqChannelSlot; CHANNEL_COUNT],
    pub streams: [EqStreamSlot; MAX_STREAMS],
}

const _: () = {
    assert!(size_of::<EqBandWire>() == 20);
    assert!(size_of::<EqShmHeader>() == 64);
    assert!(offset_of!(EqShmHeader, heartbeat_ms) == 8);
    assert!(offset_of!(EqShmHeader, global_enabled) == 16);
    assert!(offset_of!(EqShmHeader, next_stream_id) == 20);

    assert!(size_of::<EqChannelSlot>() == 256);
    assert!(offset_of!(EqChannelSlot, active) == 4);
    assert!(offset_of!(EqChannelSlot, band_count) == 8);
    assert!(offset_of!(EqChannelSlot, preamp_db) == 12);
    assert!(offset_of!(EqChannelSlot, bands) == 16);

    assert!(size_of::<EqStreamSlot>() == 128);
    assert!(offset_of!(EqStreamSlot, stream_id) == 4);
    assert!(offset_of!(EqStreamSlot, last_process_ms) == 8);
    assert!(offset_of!(EqStreamSlot, endpoint_hash) == 16);
    assert!(offset_of!(EqStreamSlot, sample_rate) == 24);
    assert!(offset_of!(EqStreamSlot, channel_count) == 28);
    assert!(offset_of!(EqStreamSlot, assigned_channel) == 32);
    assert!(offset_of!(EqStreamSlot, pre_peak_bits) == 36);
    assert!(offset_of!(EqStreamSlot, post_peak_bits) == 40);
    assert!(offset_of!(EqStreamSlot, last_bucket_tick) == 44);
    assert!(offset_of!(EqStreamSlot, peak_history) == 48);

    assert!(offset_of!(EqShmLayout, channels) == 64);
    assert!(offset_of!(EqShmLayout, streams) == 1088);
    assert!(size_of::<EqShmLayout>() == 9280);
};

#[derive(Clone, Copy, Debug)]
pub struct ChannelConfigSnapshot {
    pub seq: u32,
    pub active: bool,
    pub band_count: usize,
    pub preamp_db: f32,
    pub bands: [EqBandWire; MAX_BANDS],
}

pub fn fnv1a_64_lowercase(s: &str) -> u64 {
    let mut hash: u64 = 0xcbf2_9ce4_8422_2325;
    for b in s.bytes() {
        let lower = b.to_ascii_lowercase();
        hash ^= lower as u64;
        hash = hash.wrapping_mul(0x0100_0000_01b3);
    }
    hash
}

const GENERIC_READ: u32 = 0x8000_0000;
const GENERIC_WRITE: u32 = 0x4000_0000;
const FILE_SHARE_READ: u32 = 0x0000_0001;
const FILE_SHARE_WRITE: u32 = 0x0000_0002;
const FILE_SHARE_DELETE: u32 = 0x0000_0004;
const OPEN_EXISTING: u32 = 3;
const FILE_ATTRIBUTE_NORMAL: u32 = 0x0000_0080;
const PAGE_READWRITE: u32 = 0x04;
const FILE_MAP_ALL_ACCESS: u32 = 0x000F_001F;
const INVALID_HANDLE_VALUE: isize = -1;

#[link(name = "kernel32")]
unsafe extern "system" {
    fn CreateFileW(
        lp_file_name: *const u16,
        dw_desired_access: u32,
        dw_share_mode: u32,
        lp_security_attributes: *mut c_void,
        dw_creation_disposition: u32,
        dw_flags_and_attributes: u32,
        h_template_file: *mut c_void,
    ) -> *mut c_void;
    fn CreateFileMappingW(
        h_file: *mut c_void,
        lp_file_mapping_attributes: *mut c_void,
        fl_protect: u32,
        dw_maximum_size_high: u32,
        dw_maximum_size_low: u32,
        lp_name: *const u16,
    ) -> *mut c_void;
    fn MapViewOfFile(
        h_file_mapping_object: *mut c_void,
        dw_desired_access: u32,
        dw_file_offset_high: u32,
        dw_file_offset_low: u32,
        dw_number_of_bytes_to_map: usize,
    ) -> *mut c_void;
    fn UnmapViewOfFile(lp_base_address: *const c_void) -> i32;
    fn CloseHandle(h_object: *mut c_void) -> i32;
    pub fn GetTickCount64() -> u64;
}

pub struct ShmMapping {
    base: *mut EqShmLayout,
    mapping_handle: *mut c_void,
    file_handle: *mut c_void,
}

unsafe impl Send for ShmMapping {}
unsafe impl Sync for ShmMapping {}

impl ShmMapping {
    pub fn open_default() -> Option<Self> {
        let path = std::env::var(SHM_PATH_ENV).unwrap_or_else(|_| DEFAULT_SHM_PATH.to_string());
        Self::open_path(&path)
    }

    pub fn open_path(path: &str) -> Option<Self> {
        let mut wide: Vec<u16> = path.encode_utf16().collect();
        wide.push(0);

        unsafe {
            let file = CreateFileW(
                wide.as_ptr(),
                GENERIC_READ | GENERIC_WRITE,
                FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                ptr::null_mut(),
                OPEN_EXISTING,
                FILE_ATTRIBUTE_NORMAL,
                ptr::null_mut(),
            );
            if file.is_null() || file as isize == INVALID_HANDLE_VALUE {
                return None;
            }

            let mapping = CreateFileMappingW(
                file,
                ptr::null_mut(),
                PAGE_READWRITE,
                0,
                size_of::<EqShmLayout>() as u32,
                ptr::null(),
            );
            if mapping.is_null() {
                CloseHandle(file);
                return None;
            }

            let view = MapViewOfFile(
                mapping,
                FILE_MAP_ALL_ACCESS,
                0,
                0,
                size_of::<EqShmLayout>(),
            );
            if view.is_null() {
                CloseHandle(mapping);
                CloseHandle(file);
                return None;
            }

            let layout = view as *mut EqShmLayout;
            let magic = ptr::read_volatile(&(*layout).header.magic);
            let version = ptr::read_volatile(&(*layout).header.version);
            if magic != EQ_SHM_MAGIC || version != EQ_SHM_VERSION {
                UnmapViewOfFile(view);
                CloseHandle(mapping);
                CloseHandle(file);
                return None;
            }

            Some(Self {
                base: layout,
                mapping_handle: mapping,
                file_handle: file,
            })
        }
    }

    #[inline]
    pub fn layout(&self) -> &EqShmLayout {
        unsafe { &*self.base }
    }

    #[inline]
    pub fn is_active(&self, now_ms: u64) -> bool {
        let header = &self.layout().header;
        if header.global_enabled.load(Ordering::Acquire) == 0 {
            return false;
        }
        let hb = header.heartbeat_ms.load(Ordering::Acquire);
        hb != 0 && now_ms.saturating_sub(hb) <= HEARTBEAT_TIMEOUT_MS
    }

    #[inline]
    pub fn channel_seq(&self, channel_idx: usize) -> u32 {
        if channel_idx >= CHANNEL_COUNT {
            return 0;
        }
        self.layout().channels[channel_idx].seq.load(Ordering::Acquire)
    }

    /// Lock-free seqlock read. Returns `None` if a writer is concurrently updating after 4 retries.
    pub fn read_channel(&self, channel_idx: usize) -> Option<ChannelConfigSnapshot> {
        if channel_idx >= CHANNEL_COUNT {
            return None;
        }
        let slot = &self.layout().channels[channel_idx];
        for _ in 0..4 {
            let seq1 = slot.seq.load(Ordering::Acquire);
            if seq1 & 1 != 0 {
                continue;
            }

            let active = unsafe { ptr::read_volatile(&slot.active) } != 0;
            let raw_count = unsafe { ptr::read_volatile(&slot.band_count) } as usize;
            let band_count = raw_count.min(MAX_BANDS);
            let preamp_db = unsafe { ptr::read_volatile(&slot.preamp_db) };
            let mut bands = [EqBandWire::default(); MAX_BANDS];
            for (i, out) in bands.iter_mut().enumerate().take(band_count) {
                *out = unsafe { ptr::read_volatile(&slot.bands[i]) };
            }

            std::sync::atomic::fence(Ordering::Acquire);
            let seq2 = slot.seq.load(Ordering::Acquire);
            if seq1 == seq2 {
                return Some(ChannelConfigSnapshot {
                    seq: seq1,
                    active,
                    band_count,
                    preamp_db,
                    bands,
                });
            }
        }
        None
    }

    pub fn claim_stream_slot(
        &self,
        endpoint_hash: u64,
        sample_rate: u32,
        channel_count: u32,
    ) -> Option<usize> {
        let now_ms = unsafe { GetTickCount64() };
        let layout = self.layout();

        for (idx, slot) in layout.streams.iter().enumerate() {
            let claimed = slot
                .in_use
                .compare_exchange(0, 1, Ordering::AcqRel, Ordering::Acquire)
                .is_ok();
            let reclaimed = if claimed {
                true
            } else {
                let last = slot.last_process_ms.load(Ordering::Acquire);
                last != 0
                    && now_ms.saturating_sub(last) > STREAM_STALE_MS
                    && slot
                        .last_process_ms
                        .compare_exchange(last, now_ms, Ordering::AcqRel, Ordering::Acquire)
                        .is_ok()
            };

            if reclaimed {
                let id = layout.header.next_stream_id.fetch_add(1, Ordering::Relaxed).wrapping_add(1);
                slot.stream_id.store(id, Ordering::Relaxed);
                slot.endpoint_hash.store(endpoint_hash, Ordering::Relaxed);
                slot.sample_rate.store(sample_rate, Ordering::Relaxed);
                slot.channel_count.store(channel_count, Ordering::Relaxed);
                slot.assigned_channel.store(UNASSIGNED_CHANNEL, Ordering::Release);
                slot.pre_peak_bits.store(0, Ordering::Relaxed);
                slot.post_peak_bits.store(0, Ordering::Relaxed);
                slot.last_bucket_tick.store((now_ms / PEAK_BUCKET_MS) as u32, Ordering::Relaxed);
                for bucket in &slot.peak_history {
                    bucket.store(0, Ordering::Relaxed);
                }
                slot.last_process_ms.store(now_ms, Ordering::Release);
                return Some(idx);
            }
        }
        None
    }

    pub fn release_stream_slot(&self, slot_idx: usize) {
        if slot_idx >= MAX_STREAMS {
            return;
        }
        let slot = &self.layout().streams[slot_idx];
        slot.assigned_channel.store(UNASSIGNED_CHANNEL, Ordering::Relaxed);
        slot.pre_peak_bits.store(0, Ordering::Relaxed);
        slot.post_peak_bits.store(0, Ordering::Relaxed);
        slot.last_process_ms.store(0, Ordering::Relaxed);
        slot.in_use.store(0, Ordering::Release);
    }

    #[inline]
    pub fn assigned_channel(&self, slot_idx: usize) -> u32 {
        if slot_idx >= MAX_STREAMS {
            return UNASSIGNED_CHANNEL;
        }
        self.layout().streams[slot_idx].assigned_channel.load(Ordering::Acquire)
    }

    #[inline]
    pub fn record_peaks(&self, slot_idx: usize, now_ms: u64, pre_peak: f32, post_peak: f32) {
        if slot_idx >= MAX_STREAMS {
            return;
        }
        let slot = &self.layout().streams[slot_idx];
        slot.last_process_ms.store(now_ms, Ordering::Release);
        slot.pre_peak_bits.store(pre_peak.to_bits(), Ordering::Relaxed);
        slot.post_peak_bits.store(post_peak.to_bits(), Ordering::Relaxed);

        let cur_tick = (now_ms / PEAK_BUCKET_MS) as u32;
        let prev_tick = slot.last_bucket_tick.load(Ordering::Relaxed);
        if cur_tick == prev_tick {
            let bucket = (cur_tick as usize) % PEAK_BUCKETS;
            let prev = f32::from_bits(slot.peak_history[bucket].load(Ordering::Relaxed));
            if post_peak > prev {
                slot.peak_history[bucket].store(post_peak.to_bits(), Ordering::Relaxed);
            }
        } else {
            let delta = cur_tick.wrapping_sub(prev_tick) as usize;
            if delta >= PEAK_BUCKETS {
                for b in &slot.peak_history {
                    b.store(0, Ordering::Relaxed);
                }
            } else {
                for step in 1..=delta {
                    let b = (prev_tick.wrapping_add(step as u32) as usize) % PEAK_BUCKETS;
                    slot.peak_history[b].store(0, Ordering::Relaxed);
                }
            }
            let bucket = (cur_tick as usize) % PEAK_BUCKETS;
            slot.peak_history[bucket].store(post_peak.to_bits(), Ordering::Relaxed);
            slot.last_bucket_tick.store(cur_tick, Ordering::Release);
        }
    }
}

impl Drop for ShmMapping {
    fn drop(&mut self) {
        unsafe {
            if !self.base.is_null() {
                UnmapViewOfFile(self.base as *const c_void);
            }
            if !self.mapping_handle.is_null() {
                CloseHandle(self.mapping_handle);
            }
            if !self.file_handle.is_null() {
                CloseHandle(self.file_handle);
            }
        }
    }
}
