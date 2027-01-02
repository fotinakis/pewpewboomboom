use crate::shm::{EqBandWire, MAX_BANDS};

pub const MAX_AUDIO_CHANNELS: usize = 16;
pub const MAX_STAGES: usize = MAX_BANDS;
const MIN_GAIN_EPSILON: f64 = 1e-4;
const STATE_LEN: usize = MAX_STAGES * MAX_AUDIO_CHANNELS * 2;
const RAMP_MS: u32 = 15;

#[derive(Clone, Copy, Debug)]
pub struct BiquadCoefficients {
    pub b0: f32,
    pub b1: f32,
    pub b2: f32,
    pub a1: f32,
    pub a2: f32,
}

impl BiquadCoefficients {
    pub const IDENTITY: Self = Self {
        b0: 1.0,
        b1: 0.0,
        b2: 0.0,
        a1: 0.0,
        a2: 0.0,
    };

    #[inline]
    pub fn is_identity(&self) -> bool {
        self.b0 == 1.0 && self.b1 == 0.0 && self.b2 == 0.0 && self.a1 == 0.0 && self.a2 == 0.0
    }
}

/// Exact RBJ Audio EQ Cookbook calculation matching `PewPewBoomBoom.Core.BiquadMath`.
pub fn calculate_biquad(band: &EqBandWire, sample_rate_hz: f64) -> BiquadCoefficients {
    if band.enabled == 0
        || !band.gain_db.is_finite()
        || !band.freq_hz.is_finite()
        || !band.q.is_finite()
        || (band.gain_db as f64).abs() < MIN_GAIN_EPSILON
        || !sample_rate_hz.is_finite()
        || sample_rate_hz <= 100.0
    {
        return BiquadCoefficients::IDENTITY;
    }

    let freq = (band.freq_hz as f64).clamp(20.0, (sample_rate_hz * 0.48).min(20000.0));
    let gain_db = (band.gain_db as f64).clamp(-12.0, 12.0);
    let q = (band.q as f64).clamp(0.3, 10.0);

    let a = 10.0_f64.powf(gain_db / 40.0);
    let w0 = 2.0 * std::f64::consts::PI * freq / sample_rate_hz;
    let cosw = w0.cos();
    let sinw = w0.sin();
    let alpha = sinw / (2.0 * q);

    let (b0, b1, b2, a0, a1, a2) = match band.filter_type {
        0 => {
            // LowShelf
            let two_sqrt_a_alpha = 2.0 * a.sqrt() * alpha;
            (
                a * ((a + 1.0) - ((a - 1.0) * cosw) + two_sqrt_a_alpha),
                2.0 * a * ((a - 1.0) - ((a + 1.0) * cosw)),
                a * ((a + 1.0) - ((a - 1.0) * cosw) - two_sqrt_a_alpha),
                (a + 1.0) + ((a - 1.0) * cosw) + two_sqrt_a_alpha,
                -2.0 * ((a - 1.0) + ((a + 1.0) * cosw)),
                (a + 1.0) + ((a - 1.0) * cosw) - two_sqrt_a_alpha,
            )
        }
        1 => {
            // Peaking
            (
                1.0 + (alpha * a),
                -2.0 * cosw,
                1.0 - (alpha * a),
                1.0 + (alpha / a),
                -2.0 * cosw,
                1.0 - (alpha / a),
            )
        }
        2 => {
            // HighShelf
            let two_sqrt_a_alpha = 2.0 * a.sqrt() * alpha;
            (
                a * ((a + 1.0) + ((a - 1.0) * cosw) + two_sqrt_a_alpha),
                -2.0 * a * ((a - 1.0) + ((a + 1.0) * cosw)),
                a * ((a + 1.0) + ((a - 1.0) * cosw) - two_sqrt_a_alpha),
                (a + 1.0) - ((a - 1.0) * cosw) + two_sqrt_a_alpha,
                2.0 * ((a - 1.0) - ((a + 1.0) * cosw)),
                (a + 1.0) - ((a - 1.0) * cosw) - two_sqrt_a_alpha,
            )
        }
        _ => return BiquadCoefficients::IDENTITY,
    };

    BiquadCoefficients {
        b0: (b0 / a0) as f32,
        b1: (b1 / a0) as f32,
        b2: (b2 / a0) as f32,
        a1: (a1 / a0) as f32,
        a2: (a2 / a0) as f32,
    }
}

#[derive(Clone, Copy)]
struct FilterBank {
    active: bool,
    preamp_linear: f32,
    stage_count: usize,
    stages: [BiquadCoefficients; MAX_STAGES],
    state: [f32; STATE_LEN],
}

impl FilterBank {
    const fn bypass() -> Self {
        Self {
            active: false,
            preamp_linear: 1.0,
            stage_count: 0,
            stages: [BiquadCoefficients::IDENTITY; MAX_STAGES],
            state: [0.0; STATE_LEN],
        }
    }

    #[inline]
    fn clear_state(&mut self) {
        self.state = [0.0; STATE_LEN];
    }

    #[inline]
    fn process_sample(&mut self, mut x: f32, ch: usize, channels: usize) -> f32 {
        if !self.active {
            return x;
        }
        x *= self.preamp_linear;
        let stride = channels * 2;
        for s in 0..self.stage_count {
            let c = self.stages[s];
            let offset = s * stride + ch * 2;
            let z1 = self.state[offset];
            let z2 = self.state[offset + 1];

            let mut y = c.b0 * x + z1;
            let mut next_z1 = c.b1 * x - c.a1 * y + z2;
            let mut next_z2 = c.b2 * x - c.a2 * y;

            if !y.is_finite() || !next_z1.is_finite() || !next_z2.is_finite() {
                y = 0.0;
                next_z1 = 0.0;
                next_z2 = 0.0;
            } else {
                if next_z1.abs() < 1e-25 {
                    next_z1 = 0.0;
                }
                if next_z2.abs() < 1e-25 {
                    next_z2 = 0.0;
                }
            }

            self.state[offset] = next_z1;
            self.state[offset + 1] = next_z2;
            x = y;
        }
        x
    }
}

/// Zero-allocation, lock-free multichannel EQ processor with 15 ms crossfade on changes.
pub struct ChannelProcessor {
    current: FilterBank,
    previous: FilterBank,
    ramp_total: usize,
    ramp_remaining: usize,
    sample_rate: u32,
}

impl ChannelProcessor {
    pub const fn new() -> Self {
        Self {
            current: FilterBank::bypass(),
            previous: FilterBank::bypass(),
            ramp_total: 1,
            ramp_remaining: 0,
            sample_rate: 48_000,
        }
    }

    pub fn reset(&mut self, sample_rate: u32) {
        self.sample_rate = sample_rate.max(8_000);
        self.ramp_total = ((self.sample_rate as usize * RAMP_MS as usize) / 1000).max(1);
        self.ramp_remaining = 0;
        self.current.clear_state();
        self.previous.clear_state();
    }

    #[inline]
    pub fn is_bypassed(&self) -> bool {
        !self.current.active && self.ramp_remaining == 0
    }

    pub fn set_bypass(&mut self) {
        if !self.current.active {
            return;
        }
        self.previous = self.current;
        self.current = FilterBank::bypass();
        self.ramp_remaining = self.ramp_total;
    }

    pub fn apply_config(&mut self, active: bool, preamp_db: f32, bands: &[EqBandWire]) {
        if !active {
            self.set_bypass();
            return;
        }

        let mut next = FilterBank::bypass();
        let sr = self.sample_rate as f64;
        for band in bands.iter().take(MAX_STAGES) {
            let coeffs = calculate_biquad(band, sr);
            if !coeffs.is_identity() {
                next.stages[next.stage_count] = coeffs;
                next.stage_count += 1;
            }
        }

        if next.stage_count == 0 {
            self.set_bypass();
            return;
        }

        let preamp = if preamp_db.is_finite() {
            preamp_db.clamp(-18.0, 0.0)
        } else {
            0.0
        };
        next.preamp_linear = 10.0_f32.powf(preamp / 20.0);
        next.active = true;

        self.previous = self.current;
        self.current = next;
        self.ramp_remaining = self.ramp_total;
    }

    /// Processes interleaved float32 PCM in place. Returns `(pre_peak, post_peak)`.
    pub fn process_interleaved(&mut self, buf: &mut [f32], channels: usize) -> (f32, f32) {
        if channels == 0 || channels > MAX_AUDIO_CHANNELS || buf.is_empty() {
            return (0.0, 0.0);
        }

        let frames = buf.len() / channels;
        let mut pre_peak = 0.0_f32;
        let mut post_peak = 0.0_f32;

        if !self.current.active && self.ramp_remaining == 0 {
            for &s in &buf[..frames * channels] {
                let a = s.abs();
                if a > pre_peak {
                    pre_peak = a;
                }
            }
            return (pre_peak, pre_peak);
        }

        for frame in 0..frames {
            let base = frame * channels;
            let fading = self.ramp_remaining > 0;
            let alpha = if fading {
                let done = self.ramp_total - self.ramp_remaining + 1;
                self.ramp_remaining -= 1;
                (done as f32) / (self.ramp_total as f32)
            } else {
                1.0
            };

            for ch in 0..channels {
                let idx = base + ch;
                let x = buf[idx];
                let ax = x.abs();
                if ax > pre_peak {
                    pre_peak = ax;
                }

                let y = if fading {
                    let y_old = self.previous.process_sample(x, ch, channels);
                    let y_new = self.current.process_sample(x, ch, channels);
                    y_old + (y_new - y_old) * alpha
                } else {
                    self.current.process_sample(x, ch, channels)
                };

                buf[idx] = y;
                let ay = y.abs();
                if ay > post_peak {
                    post_peak = ay;
                }
            }
        }

        (pre_peak, post_peak)
    }
}
