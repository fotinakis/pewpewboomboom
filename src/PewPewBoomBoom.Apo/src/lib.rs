pub mod com;
pub mod dsp;
pub mod shm;

#[cfg(test)]
mod tests {
    use crate::com::{CLSID_PEWPEWBOOMBOOM_APO, DllCanUnloadNow, DllGetClassObject, IID_ICLASS_FACTORY, S_OK};
    use crate::dsp::{ChannelProcessor, calculate_biquad};
    use crate::shm::{EqBandWire, fnv1a_64_lowercase};

    #[test]
    fn fnv1a_is_case_insensitive_and_matches_known_value() {
        let lower = fnv1a_64_lowercase("{b89177cf-ffee-47ba-a79b-303d915b7d8a}");
        let upper = fnv1a_64_lowercase("{B89177CF-FFEE-47BA-A79B-303D915B7D8A}");
        assert_eq!(lower, upper);
        assert_eq!(fnv1a_64_lowercase(""), 0xcbf2_9ce4_8422_2325);
    }

    #[test]
    fn peaking_biquad_matches_requested_gain_at_center_freq() {
        let sr = 48_000.0;
        let band = EqBandWire {
            filter_type: 1,
            enabled: 1,
            freq_hz: 1_000.0,
            gain_db: 4.0,
            q: 1.4,
        };
        let c = calculate_biquad(&band, sr);
        assert!(!c.is_identity());

        let mut proc = ChannelProcessor::new();
        proc.reset(48_000);
        proc.apply_config(true, 0.0, &[band]);

        let settle = 24_000;
        let measure = 12_000;
        let amp = 0.2_f32;
        let mut buf = vec![0.0_f32; (settle + measure) * 2];
        for frame in 0..(settle + measure) {
            let s = amp * ((2.0 * std::f32::consts::PI * 1_000.0 * frame as f32) / 48_000.0).sin();
            buf[frame * 2] = s;
            buf[frame * 2 + 1] = s;
        }
        proc.process_interleaved(&mut buf, 2);

        let mut sum_sq = 0.0_f64;
        for frame in settle..(settle + measure) {
            let s = buf[frame * 2] as f64;
            sum_sq += s * s;
        }
        let rms_db = 10.0 * ((sum_sq / measure as f64) / ((amp as f64) * (amp as f64) * 0.5)).log10();
        assert!((rms_db - 4.0).abs() < 0.1, "expected ~4.0 dB, got {rms_db}");
    }

    #[test]
    fn bypass_crossfade_converges_to_exact_passthrough() {
        let band = EqBandWire {
            filter_type: 0,
            enabled: 1,
            freq_hz: 100.0,
            gain_db: -6.0,
            q: 0.71,
        };
        let mut proc = ChannelProcessor::new();
        proc.reset(48_000);
        proc.apply_config(true, -2.0, &[band]);

        let mut warmup = vec![0.5_f32; 4_000];
        proc.process_interleaved(&mut warmup, 2);

        proc.set_bypass();
        let mut fade = vec![0.5_f32; 4_000];
        proc.process_interleaved(&mut fade, 2);
        assert!(proc.is_bypassed());

        let mut after = vec![0.25_f32, -0.75_f32, 0.1_f32, 0.9_f32];
        let expected = after.clone();
        let (pre, post) = proc.process_interleaved(&mut after, 2);
        assert_eq!(after, expected);
        assert!((pre - 0.9).abs() < 1e-6);
        assert!((post - 0.9).abs() < 1e-6);
    }

    #[test]
    fn class_factory_lookup_succeeds_and_unload_is_clean() {
        let mut ppv: *mut std::ffi::c_void = std::ptr::null_mut();
        let hr = unsafe { DllGetClassObject(&CLSID_PEWPEWBOOMBOOM_APO, &IID_ICLASS_FACTORY, &mut ppv) };
        assert_eq!(hr, S_OK);
        assert!(!ppv.is_null());
        assert_eq!(DllCanUnloadNow(), S_OK);
    }
}
