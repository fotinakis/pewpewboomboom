//! The sound of one stream. This runs on Windows' audio thread, so it never allocates, locks or waits.
use crate::filter::{BANDS, FREQUENCIES, Filter, Memory};
use crate::link::{Gains, Link, Stream};

/// How often the curve moves a step while it changes. Small steps can't be heard.
const STEPS_PER_SECOND: u32 = 1000;
/// The longest step, in dB.
const STEP: f32 = 0.1;

pub struct Sound<'a> {
    link: &'a Link,
    slot: Option<&'a Stream>,
    channels: usize,
    rate: u32,
    gains: Gains,
    filters: [Filter; BANDS],
    /// For each channel.
    memory: Vec<[Memory; BANDS]>,
}

impl<'a> Sound<'a> {
    pub fn new(link: &'a Link, engine: u32, channels: usize, rate: u32) -> Self {
        Self {
            link,
            slot: link.claim(engine),
            channels,
            rate,
            gains: [0.0; BANDS],
            filters: [Filter::FLAT; BANDS],
            memory: vec![[Memory::default(); BANDS]; channels],
        }
    }

    /// Changes one block in place.
    pub fn run(&mut self, samples: &mut [f32], now: u64) {
        let want = self.link.gains(self.slot, now);
        for part in samples.chunks_mut((self.rate / STEPS_PER_SECOND).max(1) as usize * self.channels) {
            self.step_to(&want);
            self.filter(part);
        }
        if let Some(slot) = self.slot {
            slot.heard(samples.iter().fold(0.0, |most, x| most.max(x.abs())));
        }
    }

    fn step_to(&mut self, want: &Gains) {
        for (band, (gain, want)) in self.gains.iter_mut().zip(want).enumerate() {
            if *gain != *want {
                *gain += (*want - *gain).clamp(-STEP, STEP);
                self.filters[band] = Filter::new(FREQUENCIES[band], f64::from(*gain), f64::from(self.rate));
            }
        }
    }

    fn filter(&mut self, samples: &mut [f32]) {
        for (band, filter) in self.filters.iter().enumerate() {
            for (channel, memory) in self.memory.iter_mut().map(|m| &mut m[band]).enumerate() {
                let samples = samples.iter_mut().skip(channel).step_by(self.channels);
                if *filter == Filter::FLAT {
                    samples.for_each(|x| memory.pass(f64::from(*x)));
                } else {
                    samples.for_each(|x| *x = filter.run(f64::from(*x), memory) as f32);
                }
                memory.clean();
            }
        }
    }
}

impl Drop for Sound<'_> {
    fn drop(&mut self) {
        if let Some(slot) = self.slot {
            slot.release();
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::link::STREAMS;
    use crate::link::tests::{link, write};
    use std::f64::consts::TAU;
    use std::sync::atomic::Ordering::Relaxed;

    const RATE: u32 = 48_000;

    fn tone(frequency: f64, frames: usize, channels: usize) -> Vec<f32> {
        (0..frames * channels).map(|i| ((TAU * frequency * (i / channels) as f64 / f64::from(RATE)).sin() * 0.1) as f32).collect()
    }

    fn play(sound: &mut Sound, samples: &mut [f32], channels: usize) {
        samples.chunks_mut(480 * channels).for_each(|block| sound.run(block, 0));
    }

    /// Level of one channel in dB, relative to `tone`, once everything has settled.
    fn level(samples: &[f32], channel: usize, channels: usize) -> f64 {
        let settled: Vec<f64> = samples.iter().skip(channel).step_by(channels).skip(RATE as usize / 2).map(|x| f64::from(*x)).collect();
        10.0 * (settled.iter().map(|x| x * x).sum::<f64>() / settled.len() as f64 / 0.005).log10()
    }

    fn gains(band: usize, gain: f32) -> Gains {
        std::array::from_fn(|b| if b == band { gain } else { 0.0 })
    }

    #[test]
    fn sound_follows_the_curve_on_every_channel() {
        for channels in [1, 2, 6, 8] {
            let link = link();
            write(&link, 0, gains(5, 6.0));
            let mut sound = Sound::new(&link, 1, channels, RATE);
            let mut samples = tone(1000.0, RATE as usize, channels);
            play(&mut sound, &mut samples, channels);
            for channel in 0..channels {
                assert!((level(&samples, channel, channels) - 6.0).abs() < 0.01, "channel {channel} of {channels}");
            }
        }
    }

    #[test]
    fn channels_do_not_mix() {
        let link = link();
        write(&link, 0, [6.0; BANDS]);
        let mut samples = tone(1000.0, RATE as usize, 2);
        samples.iter_mut().skip(1).step_by(2).for_each(|x| *x = 0.0);
        play(&mut Sound::new(&link, 1, 2, RATE), &mut samples, 2);
        assert!(samples.iter().skip(1).step_by(2).all(|x| *x == 0.0));
    }

    #[test]
    fn a_flat_curve_changes_no_bit() {
        let link = link();
        let before = tone(440.0, 4800, 2);
        let mut after = before.clone();
        play(&mut Sound::new(&link, 1, 2, RATE), &mut after, 2);
        assert_eq!(before, after);
    }

    #[test]
    fn a_change_makes_no_click() {
        let link = link();
        let mut sound = Sound::new(&link, 1, 1, RATE);
        let mut samples = tone(100.0, RATE as usize, 1);
        for (n, block) in samples.chunks_mut(480).enumerate() {
            if n % 20 == 0 {
                write(&link, 0, if n % 40 == 0 { [12.0; BANDS] } else { [-12.0; BANDS] });
            }
            sound.run(block, 0);
        }
        // A click bends the waveform far more sharply than the tone at its loudest does.
        let bend = samples.windows(3).map(|w| (w[0] - 2.0 * w[1] + w[2]).abs()).fold(0.0, f32::max);
        let loudest = samples.iter().fold(0f32, |most, x| most.max(x.abs()));
        assert!(bend < loudest * (TAU * 100.0 / f64::from(RATE)).powi(2) as f32 * 12.0, "{bend} at {loudest}");
    }

    #[test]
    fn going_flat_ends_in_unchanged_sound() {
        let link = link();
        write(&link, 0, [12.0; BANDS]);
        let mut sound = Sound::new(&link, 1, 2, RATE);
        play(&mut sound, &mut tone(440.0, 24_000, 2), 2);
        write(&link, 0, [0.0; BANDS]);
        play(&mut sound, &mut tone(440.0, 24_000, 2), 2);
        let before = tone(440.0, 4800, 2);
        let mut after = before.clone();
        play(&mut sound, &mut after, 2);
        assert_eq!(before, after);
    }

    #[test]
    fn sound_recovers_from_a_broken_sample() {
        for broken in [f32::NAN, f32::INFINITY, f32::MAX] {
            let link = link();
            write(&link, 0, [6.0; BANDS]);
            let mut sound = Sound::new(&link, 1, 1, RATE);
            let mut samples = tone(1000.0, RATE as usize, 1);
            samples[1000] = broken;
            play(&mut sound, &mut samples, 1);
            assert!(samples[RATE as usize / 2..].iter().all(|x| x.is_finite() && x.abs() < 1.0), "{broken}");
        }
    }

    #[test]
    fn the_app_sees_the_level_that_leaves() {
        let link = link();
        write(&link, 0, gains(5, 6.0));
        let mut sound = Sound::new(&link, 1, 2, RATE);
        let mut samples = tone(1000.0, 4800, 2);
        play(&mut sound, &mut samples, 2);
        let peak = samples[4320 * 2..].iter().fold(0f32, |most, x| most.max(x.abs()));
        assert_eq!(link.streams[0].blocks.load(Relaxed), 10);
        assert_eq!(f32::from_bits(link.streams[0].peaks[9].load(Relaxed)), peak);
        drop(sound);
        assert_eq!(link.streams[0].owner.load(Relaxed), 0);
    }

    #[test]
    fn one_stream_too_many_still_plays() {
        let link = link();
        write(&link, 0, gains(5, 6.0));
        let _all: Vec<_> = (0..STREAMS).map(|_| Sound::new(&link, 1, 1, RATE)).collect();
        let mut samples = tone(1000.0, RATE as usize, 1);
        play(&mut Sound::new(&link, 1, 1, RATE), &mut samples, 1);
        assert!((level(&samples, 0, 1) - 6.0).abs() < 0.01);
    }
}
