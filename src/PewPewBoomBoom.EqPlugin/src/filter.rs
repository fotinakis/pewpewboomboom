//! One band of the equalizer: a peak filter that follows the analog curve at any sample rate.
use std::f64::consts::TAU;

/// The middle of each band, in Hz.
pub const FREQUENCIES: [f64; 10] = [31.0, 62.0, 125.0, 250.0, 500.0, 1000.0, 2000.0, 4000.0, 8000.0, 16000.0];
pub const BANDS: usize = FREQUENCIES.len();
/// One octave wide, the distance between two bands.
const Q: f64 = 1.41;

#[derive(Clone, Copy, PartialEq, Debug)]
pub struct Filter {
    b: [f64; 3],
    a: [f64; 2],
}

/// The last two samples of one channel that went into a filter and came out of it, newest first. Unlike in shorter
/// forms, nothing here depends on the filter, so the filter can change while it plays without a click.
#[derive(Clone, Copy, Default)]
pub struct Memory {
    into: [f64; 2],
    out: [f64; 2],
}

impl Memory {
    /// What a flat filter remembers after this sample.
    pub fn pass(&mut self, sample: f64) {
        self.into = [sample, self.into[0]];
        self.out = self.into;
    }

    /// Silence has to end in true zeros, because tiny numbers are slow. A broken sample must not stay forever.
    pub fn clean(&mut self) {
        for value in self.into.iter_mut().chain(&mut self.out).filter(|v| !(1e-20..1e20).contains(&v.abs())) {
            *value = 0.0;
        }
    }
}

impl Filter {
    pub const FLAT: Self = Self { b: [1.0, 0.0, 0.0], a: [0.0, 0.0] };

    /// The usual ways to turn an analog filter into a digital one bend the treble. This one, by Martin Vicanek
    /// ("Matched Second Order Digital Filters"), keeps the level right at 0 Hz, at the peak, and close to it elsewhere.
    pub fn new(frequency: f64, gain: f64, rate: f64) -> Self {
        // Below 0.0005 dB nothing changes that anyone could measure in the sound.
        if gain.abs() < 5e-4 || frequency > rate * 0.45 {
            return Self::FLAT;
        }
        let boost = Self::boost(TAU * frequency / rate, 10f64.powf(gain.abs() / 20.0));
        if gain > 0.0 { boost } else { boost.inverse() }
    }

    fn boost(w: f64, gain: f64) -> Self {
        let q = 1.0 / (2.0 * Q * gain.sqrt());
        let a1 = -2.0 * (-q * w).exp() * ((1.0 - q * q).sqrt() * w).cos();
        let a2 = (-2.0 * q * w).exp();

        let p1 = (w / 2.0).sin().powi(2);
        let p0 = 1.0 - p1;
        let (d0, d1, d2) = ((1.0 + a1 + a2).powi(2), (1.0 - a1 + a2).powi(2), -4.0 * a2);
        let r1 = (d0 * p0 + d1 * p1 + d2 * 4.0 * p0 * p1) * gain * gain;
        let r2 = (d1 - d0 + 4.0 * (p0 - p1) * d2) * gain * gain;
        let n0 = d0;
        let n2 = (r1 - r2 * p1 - n0) / (4.0 * p1 * p1);
        let n1 = r2 + n0 + 4.0 * (p1 - p0) * n2;

        let (low, high) = (n0.sqrt(), n1.max(0.0).sqrt());
        let half = (low + high) / 2.0;
        let b0 = (half + (half * half + n2).max(0.0).sqrt()) / 2.0;
        Self { b: [b0, (low - high) / 2.0, -n2 / (4.0 * b0)], a: [a1, a2] }
    }

    /// A cut is the exact opposite of a boost.
    fn inverse(self) -> Self {
        let Self { b: [b0, b1, b2], a: [a1, a2] } = self;
        Self { b: [1.0 / b0, a1 / b0, a2 / b0], a: [b1 / b0, b2 / b0] }
    }

    pub fn run(&self, sample: f64, memory: &mut Memory) -> f64 {
        let Memory { into, out } = memory;
        let result = self.b[0] * sample + self.b[1] * into[0] + self.b[2] * into[1] - self.a[0] * out[0] - self.a[1] * out[1];
        *into = [sample, into[0]];
        *out = [result, out[0]];
        result
    }
}

#[cfg(test)]
pub mod tests {
    use super::*;

    impl Filter {
        /// Gain in dB at a frequency.
        pub fn response(&self, frequency: f64, rate: f64) -> f64 {
            let w = TAU * frequency / rate;
            let power = |c: [f64; 3]| {
                let re = c[0] + c[1] * w.cos() + c[2] * (2.0 * w).cos();
                let im = c[1] * w.sin() + c[2] * (2.0 * w).sin();
                re * re + im * im
            };
            10.0 * (power(self.b) / power([1.0, self.a[0], self.a[1]])).log10()
        }

        fn is_stable(&self) -> bool {
            self.a[1].abs() < 1.0 && self.a[0].abs() < 1.0 + self.a[1]
        }
    }

    /// Gain in dB of the analog filter that the digital one stands for.
    fn analog(center: f64, gain: f64, frequency: f64) -> f64 {
        let (x, a) = (frequency / center, 10f64.powf(gain / 40.0));
        let part = |width: f64| (1.0 - x * x).powi(2) + (x * width / Q).powi(2);
        10.0 * (part(a) / part(1.0 / a)).log10()
    }

    fn sweep(rate: f64) -> impl Iterator<Item = f64> {
        (0..200).map(|i| 20.0 * 1000f64.powf(i as f64 / 199.0)).filter(move |f| *f < rate * 0.45)
    }

    #[test]
    fn every_band_follows_the_analog_curve_at_every_rate() {
        for rate in [44_100.0, 48_000.0, 96_000.0, 192_000.0] {
            for center in FREQUENCIES {
                for gain in [-24.0, -12.0, -1.0, 1.0, 12.0, 24.0] {
                    let filter = Filter::new(center, gain, rate);
                    assert!((filter.response(center, rate) - gain).abs() < 1e-6, "{center} Hz, {gain} dB at {rate}");
                    let worst = sweep(rate).map(|f| (filter.response(f, rate) - analog(center, gain, f)).abs()).fold(0.0, f64::max);
                    assert!(worst < 1.0, "{center} Hz, {gain} dB at {rate}: off by {worst}");
                }
            }
        }
    }

    #[test]
    fn every_gain_gives_a_filter_that_settles() {
        for rate in [8_000.0, 44_100.0, 48_000.0, 384_000.0] {
            for center in FREQUENCIES {
                for step in -240..=240 {
                    let gain = f64::from(step) / 10.0;
                    let filter = Filter::new(center, gain, rate);
                    assert!(filter.is_stable() && filter.b.iter().all(|b| b.is_finite()), "{center} Hz, {gain} dB at {rate}: {filter:?}");
                }
            }
        }
    }

    #[test]
    fn no_gain_and_bands_the_rate_cannot_carry_are_flat() {
        assert_eq!(Filter::new(1000.0, 0.0, 48_000.0), Filter::FLAT);
        assert_eq!(Filter::new(16_000.0, 12.0, 16_000.0), Filter::FLAT);
    }
}
