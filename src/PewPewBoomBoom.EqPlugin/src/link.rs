//! The memory that the app and the plug-in share. The app writes the curves and tells each stream which one is its
//! own. Every program of the logged-in user can write here, so the plug-in checks each number that it reads.
//!
//! The app has the same layout. A change to it needs a new `FILE` name, so that an app and a plug-in from different
//! versions never read each other's numbers.
use crate::filter::BANDS;
use std::sync::atomic::{AtomicU32, AtomicU64, Ordering::*};

pub const FILE: &str = "eq-link-1.bin";
pub const CURVES: usize = 4;
pub const STREAMS: usize = 64;
/// Blocks of history for each stream.
pub const PEAKS: usize = 32;
/// Stands for a stream whose app isn't known yet, and for a flat curve.
pub const NONE: u32 = u32::MAX;
/// Without a sign of life from the app for this long, sound passes through unchanged.
const PATIENCE_MS: u64 = 5000;
/// Two channels' worth of the most that the app allows.
const MAX_GAIN: f32 = 24.0;

pub type Gains = [f32; BANDS];

/// The app reads this to find out whose sound a stream is.
#[repr(C)]
pub struct Stream {
    /// Process id of the audio engine that uses this slot, or 0 when it is free.
    pub owner: AtomicU32,
    /// Changes whenever the slot goes to another stream.
    pub turn: AtomicU32,
    /// Written by the app.
    pub curve: AtomicU32,
    /// Number of blocks so far. Block n left its highest level in `peaks[n % PEAKS]`.
    pub blocks: AtomicU32,
    pub peaks: [AtomicU32; PEAKS],
}

#[repr(C)]
pub struct Link {
    /// The app's last sign of life, in GetTickCount64 time.
    pub alive: AtomicU64,
    /// The curve for streams whose app isn't known yet.
    pub fallback: AtomicU32,
    unused: AtomicU32,
    /// In dB, as the bits of an f32.
    pub curves: [[AtomicU32; BANDS]; CURVES],
    pub streams: [Stream; STREAMS],
}

impl Link {
    /// The gains for a stream, or for one without a slot. Anything that makes no sense is flat.
    pub fn gains(&self, stream: Option<&Stream>, now: u64) -> Gains {
        // The file outlives a restart of the PC, when the clock starts again at 0.
        if now.abs_diff(self.alive.load(Acquire)) >= PATIENCE_MS {
            return [0.0; BANDS];
        }
        let curve = match stream.map_or(NONE, |s| s.curve.load(Relaxed)) {
            NONE => self.fallback.load(Relaxed),
            known => known,
        };
        self.curves.get(curve as usize).map_or([0.0; BANDS], |curve| {
            std::array::from_fn(|band| {
                let gain = f32::from_bits(curve[band].load(Relaxed));
                if gain.is_finite() { gain.clamp(-MAX_GAIN, MAX_GAIN) } else { 0.0 }
            })
        })
    }

    /// Finds a slot for a new stream. Once no free one is left, it takes over those of an audio engine that is gone.
    pub fn claim(&self, engine: u32) -> Option<&Stream> {
        let take = |fits: fn(u32, u32) -> bool| {
            self.streams.iter().find(|s| {
                let old = s.owner.load(Relaxed);
                fits(old, engine) && s.owner.compare_exchange(old, engine, AcqRel, Relaxed).is_ok()
            })
        };
        let slot = take(|old, _| old == 0).or_else(|| take(|old, engine| old != engine))?;
        slot.curve.store(NONE, Relaxed);
        slot.peaks.iter().for_each(|p| p.store(0, Relaxed));
        slot.turn.fetch_add(1, Release);
        Some(slot)
    }
}

impl Stream {
    /// Notes the highest level of the block that has just left the plug-in.
    pub fn heard(&self, peak: f32) {
        let n = self.blocks.load(Relaxed);
        self.peaks[n as usize % PEAKS].store(peak.to_bits(), Relaxed);
        self.blocks.store(n.wrapping_add(1), Release);
    }

    pub fn release(&self) {
        self.owner.store(0, Release);
    }
}

#[cfg(test)]
pub mod tests {
    use super::*;
    use std::mem::offset_of;

    pub fn link() -> Box<Link> {
        // SAFETY: it holds only atomic numbers, for which zero is a valid value.
        unsafe { Box::<Link>::new_zeroed().assume_init() }
    }

    pub fn write(link: &Link, curve: usize, gains: Gains) {
        link.curves[curve].iter().zip(gains).for_each(|(to, gain)| to.store(gain.to_bits(), Relaxed));
    }

    /// The app's tests hold the same numbers.
    #[test]
    fn the_layout_is_the_one_the_app_knows() {
        assert_eq!((offset_of!(Link, alive), offset_of!(Link, fallback), offset_of!(Link, curves), offset_of!(Link, streams)), (0, 8, 16, 176));
        assert_eq!((offset_of!(Stream, owner), offset_of!(Stream, turn), offset_of!(Stream, curve)), (0, 4, 8));
        assert_eq!((offset_of!(Stream, blocks), offset_of!(Stream, peaks)), (12, 16));
        assert_eq!((size_of::<Stream>(), size_of::<Link>()), (144, 9392));
    }

    #[test]
    fn a_stream_gets_its_own_curve_or_the_fallback() {
        let link = link();
        write(&link, 0, [1.0; BANDS]);
        write(&link, 3, [3.0; BANDS]);
        link.fallback.store(3, Relaxed);
        let stream = link.claim(7).unwrap();
        assert_eq!(link.gains(Some(stream), 0), [3.0; BANDS]);
        assert_eq!(link.gains(None, 0), [3.0; BANDS]);
        stream.curve.store(0, Relaxed);
        assert_eq!(link.gains(Some(stream), 0), [1.0; BANDS]);
        for nonsense in [CURVES as u32, NONE - 1] {
            stream.curve.store(nonsense, Relaxed);
            assert_eq!(link.gains(Some(stream), 0), [0.0; BANDS]);
        }
    }

    #[test]
    fn everything_is_flat_without_the_app() {
        let link = link();
        write(&link, 0, [1.0; BANDS]);
        link.alive.store(100_000, Relaxed);
        assert_eq!(link.gains(None, 104_999), [1.0; BANDS]);
        assert_eq!(link.gains(None, 105_000), [0.0; BANDS]);
        assert_eq!(link.gains(None, 10), [0.0; BANDS], "after a restart of the PC");
    }

    #[test]
    fn wild_gains_are_tamed() {
        let link = link();
        let mut gains = [0.0; BANDS];
        gains[..5].copy_from_slice(&[f32::NAN, f32::INFINITY, 1e9, -1e9, 5.0]);
        write(&link, 0, gains);
        assert_eq!(link.gains(None, 0)[..5], [0.0, 0.0, 24.0, -24.0, 5.0]);
    }

    #[test]
    fn slots_come_back() {
        let link = link();
        let all: Vec<_> = (0..STREAMS).map(|_| link.claim(1).unwrap()).collect();
        assert!(link.claim(1).is_none());
        let turn = all[5].turn.load(Relaxed);
        all[5].curve.store(2, Relaxed);
        all[5].release();
        let again = link.claim(1).unwrap();
        assert!(std::ptr::eq(again, all[5]));
        assert_eq!((again.curve.load(Relaxed), again.turn.load(Relaxed)), (NONE, turn + 1));
        assert!(link.claim(2).is_some(), "the audio engine has crashed and a new one runs");
    }

    #[test]
    fn a_stream_keeps_its_last_levels() {
        let link = link();
        let stream = link.claim(1).unwrap();
        (0..PEAKS + 2).for_each(|n| stream.heard(n as f32));
        assert_eq!(stream.blocks.load(Relaxed), PEAKS as u32 + 2);
        assert_eq!(f32::from_bits(stream.peaks[1].load(Relaxed)), PEAKS as f32 + 1.0);
    }
}
