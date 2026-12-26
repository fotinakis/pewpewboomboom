//! The COM object that Windows' audio engine creates for every stream. The engine makes it part of a bigger object of
//! its own (aggregation), so each interface passes questions about identity on to that one.
use crate::shared;
use crate::sound::Sound;
use crate::windows::*;
use std::ptr::null_mut;
use std::sync::atomic::{AtomicU32, Ordering::*};

pub const CLASS: Guid = Guid::new(0x5d0f3c52_7b1e_4a0c_9f64_2e8a61c7b390);

/// Interface `N` handed out points at slot `N`, so the methods find the object by going back that many pointers.
#[repr(C)]
struct Effect {
    identity: &'static Unknown,
    apo: &'static Apo,
    rt: &'static ApoRt,
    configuration: &'static ApoConfiguration,
    system_effects: &'static SystemEffects2,
    outer: Pointer,
    references: AtomicU32,
    channels: u32,
    bytes_per_frame: usize,
    /// None while the stream is closed, and for a format that this plug-in leaves alone.
    sound: Option<Sound<'static>>,
}

static IDENTITY: Unknown = Unknown { query: own_query, add_ref: own_add_ref, release: own_release };
static APO: Apo = Apo {
    unknown: outer_unknown::<1>(),
    reset,
    latency,
    properties,
    initialize,
    is_input_supported: negotiate,
    is_output_supported: negotiate,
    channel_count,
};
static RT: ApoRt = ApoRt { unknown: outer_unknown::<2>(), process, input_frames: same_frames, output_frames: same_frames };
static CONFIGURATION: ApoConfiguration = ApoConfiguration { unknown: outer_unknown::<3>(), lock, unlock };
static SYSTEM_EFFECTS: SystemEffects2 = SystemEffects2 { unknown: outer_unknown::<4>(), effects };

/// Creates the object, as part of `outer` unless that is null.
///
/// # Safety
/// Called by COM, with pointers that are valid by its rules.
pub unsafe fn create(outer: Pointer, interface: *const Guid, out: *mut Pointer) -> Status {
    unsafe {
        *out = null_mut();
        if !outer.is_null() && *interface != IID_UNKNOWN {
            return CLASS_E_NOAGGREGATION;
        }
        // Opened here, so that the audio thread never has to.
        shared::link();
        let effect = Box::into_raw(Box::new(Effect {
            identity: &IDENTITY,
            apo: &APO,
            rt: &RT,
            configuration: &CONFIGURATION,
            system_effects: &SYSTEM_EFFECTS,
            outer,
            references: AtomicU32::new(1),
            channels: 0,
            bytes_per_frame: 0,
            sound: None,
        }));
        if outer.is_null() {
            (*effect).outer = effect.cast();
        }
        let status = own_query(effect.cast(), interface, out);
        own_release(effect.cast());
        status
    }
}

unsafe fn effect<const SLOT: usize>(this: Pointer) -> *mut Effect {
    unsafe { this.cast::<Pointer>().sub(SLOT).cast() }
}

unsafe extern "system" fn own_query(this: Pointer, interface: *const Guid, out: *mut Pointer) -> Status {
    unsafe {
        let slot = match *interface {
            IID_UNKNOWN => 0,
            IID_APO => 1,
            IID_APO_RT => 2,
            IID_APO_CONFIGURATION => 3,
            IID_SYSTEM_EFFECTS | IID_SYSTEM_EFFECTS_2 => 4,
            _ => {
                *out = null_mut();
                return E_NOINTERFACE;
            }
        };
        *out = this.cast::<Pointer>().add(slot).cast();
        (unknown(*out).add_ref)(*out);
        S_OK
    }
}

unsafe extern "system" fn own_add_ref(this: Pointer) -> u32 {
    unsafe { (*effect::<0>(this)).references.fetch_add(1, Relaxed) + 1 }
}

unsafe extern "system" fn own_release(this: Pointer) -> u32 {
    unsafe {
        let effect = effect::<0>(this);
        let left = (*effect).references.fetch_sub(1, AcqRel) - 1;
        if left == 0 {
            drop(Box::from_raw(effect));
        }
        left
    }
}

const fn outer_unknown<const SLOT: usize>() -> Unknown {
    Unknown { query: outer_query::<SLOT>, add_ref: outer_add_ref::<SLOT>, release: outer_release::<SLOT> }
}

unsafe extern "system" fn outer_query<const SLOT: usize>(this: Pointer, interface: *const Guid, out: *mut Pointer) -> Status {
    unsafe {
        let outer = (*effect::<SLOT>(this)).outer;
        (unknown(outer).query)(outer, interface, out)
    }
}

unsafe extern "system" fn outer_add_ref<const SLOT: usize>(this: Pointer) -> u32 {
    unsafe {
        let outer = (*effect::<SLOT>(this)).outer;
        (unknown(outer).add_ref)(outer)
    }
}

unsafe extern "system" fn outer_release<const SLOT: usize>(this: Pointer) -> u32 {
    unsafe {
        let outer = (*effect::<SLOT>(this)).outer;
        (unknown(outer).release)(outer)
    }
}

unsafe extern "system" fn reset(_: Pointer) -> Status {
    S_OK
}

unsafe extern "system" fn latency(_: Pointer, time: *mut i64) -> Status {
    unsafe { *time = 0 };
    S_OK
}

unsafe extern "system" fn properties(_: Pointer, out: *mut *mut Properties) -> Status {
    unsafe {
        let properties = CoTaskMemAlloc(size_of::<Properties>()).cast::<Properties>();
        *out = properties;
        if properties.is_null() {
            return E_OUTOFMEMORY;
        }
        properties.write(Properties {
            class: CLASS,
            flags: APO_FLAGS,
            name: [0; 256],
            copyright: [0; 256],
            major_version: 1,
            minor_version: 0,
            min_inputs: 1,
            max_inputs: 1,
            min_outputs: 1,
            max_outputs: 1,
            max_instances: u32::MAX,
            interface_count: 1,
            interfaces: [IID_APO],
        });
        S_OK
    }
}

unsafe extern "system" fn initialize(_: Pointer, _: u32, _: *const u8) -> Status {
    S_OK
}

/// Any format is fine as long as both sides have the same one. If they don't, the answer has to name the other side's:
/// only then does Windows convert the sound. After a plain yes, Windows promises apps formats that it can't open.
unsafe extern "system" fn negotiate(_: Pointer, other: Pointer, wanted: Pointer, out: *mut Pointer) -> Status {
    unsafe {
        if wanted.is_null() || out.is_null() {
            return E_POINTER;
        }
        let key = |f: Format| (f.kind, f.channels, f.bytes_per_sample, f.rate as u32);
        let (answer, status) = if other.is_null() {
            (wanted, S_OK)
        } else {
            match (format_of(other), format_of(wanted)) {
                (Ok(a), Ok(b)) if key(a) == key(b) => (wanted, S_OK),
                (Ok(_), Ok(_)) => (other, S_FALSE),
                (Err(status), _) | (_, Err(status)) => return status,
            }
        };
        (unknown(answer).add_ref)(answer);
        *out = answer;
        status
    }
}

unsafe extern "system" fn channel_count(this: Pointer, count: *mut u32) -> Status {
    unsafe { *count = (*effect::<1>(this)).channels };
    S_OK
}

/// A stream opens.
unsafe extern "system" fn lock(this: Pointer, count: u32, inputs: *const *const Connection, _: u32, _: *const *const Connection) -> Status {
    unsafe {
        if count != 1 || inputs.is_null() || (*inputs).is_null() || (**inputs).format.is_null() {
            return E_INVALIDARG;
        }
        let format = match format_of((**inputs).format) {
            Ok(format) => format,
            Err(status) => return status,
        };
        let effect = &mut *effect::<3>(this);
        effect.channels = format.channels;
        effect.bytes_per_frame = (format.channels * format.bytes_per_sample) as usize;
        // Gives its slot back before it takes a new one.
        effect.sound = None;
        if format.kind == FLOAT && format.bytes_per_sample == 4 && (1..=32).contains(&format.channels) && (8_000.0..=1e6).contains(&format.rate) {
            effect.sound = shared::link().map(|link| Sound::new(link, std::process::id(), format.channels as usize, format.rate as u32));
        }
        S_OK
    }
}

unsafe extern "system" fn unlock(this: Pointer) -> Status {
    unsafe { (*effect::<3>(this)).sound = None };
    S_OK
}

unsafe extern "system" fn same_frames(_: Pointer, frames: u32) -> u32 {
    frames
}

/// Windows shows a list of effects to apps that ask. An equalizer isn't one that they know.
unsafe extern "system" fn effects(_: Pointer, ids: *mut *mut Guid, count: *mut u32, _: Pointer) -> Status {
    unsafe {
        *ids = null_mut();
        *count = 0;
    }
    S_OK
}

/// One block of sound, on the audio thread.
unsafe extern "system" fn process(this: Pointer, _: u32, inputs: *const *const Buffer, _: u32, outputs: *const *mut Buffer) {
    unsafe {
        let (effect, input, output) = (&mut *effect::<2>(this), &**inputs, &mut **outputs);
        let frames = input.frames as usize;
        if input.state == BUFFER_VALID && frames > 0 {
            if input.samples != output.samples {
                std::ptr::copy(input.samples as *const u8, output.samples as *mut u8, frames * effect.bytes_per_frame);
            }
            if let Some(sound) = &mut effect.sound {
                let samples = std::slice::from_raw_parts_mut(output.samples as *mut f32, frames * effect.channels as usize);
                sound.run(samples, GetTickCount64());
            }
        }
        output.frames = input.frames;
        output.state = input.state;
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    /// A stand-in for Windows' description of a format.
    #[repr(C)]
    struct FakeType {
        methods: &'static MediaType,
        references: AtomicU32,
        format: Format,
    }

    unsafe extern "system" fn no_query(_: Pointer, _: *const Guid, _: *mut Pointer) -> Status {
        E_NOINTERFACE
    }
    unsafe extern "system" fn count_up(this: Pointer) -> u32 {
        unsafe { (*this.cast::<FakeType>()).references.fetch_add(1, Relaxed) + 1 }
    }
    unsafe extern "system" fn count_down(this: Pointer) -> u32 {
        unsafe { (*this.cast::<FakeType>()).references.fetch_sub(1, Relaxed) - 1 }
    }
    unsafe extern "system" fn is_compressed(_: Pointer, _: *mut i32) -> Status {
        E_NOINTERFACE
    }
    unsafe extern "system" fn is_equal(_: Pointer, _: Pointer, _: *mut u32) -> Status {
        E_NOINTERFACE
    }
    unsafe extern "system" fn uncompressed(this: Pointer, format: *mut Format) -> Status {
        unsafe { *format = (*this.cast::<FakeType>()).format };
        S_OK
    }
    unsafe extern "system" fn no_format(_: Pointer) -> *const std::ffi::c_void {
        null_mut()
    }

    static TYPE: MediaType = MediaType {
        unknown: Unknown { query: no_query, add_ref: count_up, release: count_down },
        is_compressed,
        is_equal,
        uncompressed,
        format: no_format,
    };

    fn media_type(channels: u32, rate: f32) -> FakeType {
        let format = Format { kind: FLOAT, channels, bytes_per_sample: 4, valid_bits: 32, rate, channel_mask: 0 };
        FakeType { methods: &TYPE, references: AtomicU32::new(1), format }
    }

    unsafe fn query(object: Pointer, interface: Guid) -> Pointer {
        let mut out = null_mut();
        assert_eq!(unsafe { (unknown(object).query)(object, &interface, &mut out) }, S_OK);
        out
    }

    #[test]
    fn a_format_the_output_does_not_have_is_left_to_windows() {
        let mut output = media_type(2, 48_000.0);
        let mut ask = |channels, rate, compare: bool| {
            let mut wanted = media_type(channels, rate);
            let (wanted, other) = ((&raw mut wanted).cast(), (&raw mut output).cast());
            let mut out = null_mut();
            let status = unsafe { negotiate(null_mut(), if compare { other } else { null_mut() }, wanted, &mut out) };
            (status, out == wanted, out == other)
        };
        assert_eq!(ask(2, 48_000.0, true), (S_OK, true, false));
        for (channels, rate) in [(2, 44_100.0), (2, 96_000.0), (1, 48_000.0), (6, 48_000.0), (8, 48_000.0)] {
            assert_eq!(ask(channels, rate, true), (S_FALSE, false, true), "{channels} at {rate}");
        }
        assert_eq!(ask(8, 48_000.0, false), (S_OK, true, false), "nothing to compare with");
        assert_eq!(output.references.load(Relaxed), 6, "each answer is a new reference");
    }

    #[test]
    fn a_stream_opens_plays_and_closes() {
        unsafe {
            let mut object = null_mut();
            assert_eq!(create(null_mut(), &IID_UNKNOWN, &mut object), S_OK);
            let configuration = query(object, IID_APO_CONFIGURATION);
            let rt = query(object, IID_APO_RT);
            let apo = query(object, IID_APO);
            assert_eq!(query(configuration, IID_UNKNOWN), object, "every interface leads to the same object");

            let mut kind = media_type(6, 48_000.0);
            let connection = Connection { kind: 0, buffer: 0, max_frames: 480, format: (&raw mut kind).cast(), signature: 0 };
            let connections = [&raw const connection];
            let methods = &**configuration.cast::<*const ApoConfiguration>();
            assert_eq!((methods.lock)(configuration, 1, connections.as_ptr(), 1, connections.as_ptr()), S_OK);
            let mut channels = 0;
            ((**apo.cast::<*const Apo>()).channel_count)(apo, &mut channels);
            assert_eq!(channels, 6);

            let from: Vec<f32> = (0..480 * 6).map(|i| i as f32 / 2880.0).collect();
            let mut to = vec![9.0f32; from.len()];
            let input = Buffer { samples: from.as_ptr() as usize, frames: 480, state: BUFFER_VALID, signature: 0 };
            let mut output = Buffer { samples: to.as_mut_ptr() as usize, frames: 0, state: 0, signature: 0 };
            ((**rt.cast::<*const ApoRt>()).process)(rt, 1, [&raw const input].as_ptr(), 1, [&raw mut output].as_ptr());
            assert_eq!((output.frames, output.state), (480, BUFFER_VALID));
            assert_eq!(from, to, "nobody has asked for a change");

            assert_eq!((methods.unlock)(configuration), S_OK);
            for interface in [configuration, rt, apo, object] {
                assert!((unknown(interface).release)(interface) > 0);
            }
            assert_eq!((unknown(object).release)(object), 0);
        }
    }

    #[test]
    fn as_part_of_another_object_it_answers_with_that_one() {
        unsafe {
            // Any other COM object can play the outer one.
            let mut outer = media_type(2, 48_000.0);
            let outer: Pointer = (&raw mut outer).cast();
            let mut inner = null_mut();
            assert_eq!(create(outer, &IID_APO, &mut inner), CLASS_E_NOAGGREGATION);
            assert_eq!(create(outer, &IID_UNKNOWN, &mut inner), S_OK);
            let apo = query(inner, IID_APO);
            assert_eq!((*outer.cast::<FakeType>()).references.load(Relaxed), 2, "the outer object is kept, not the inner one");
            let mut out = null_mut();
            assert_eq!((unknown(apo).query)(apo, &IID_APO_RT, &mut out), E_NOINTERFACE, "the outer object decides");
            assert_eq!((unknown(apo).release)(apo), 1);
            assert_eq!((unknown(inner).release)(inner), 0);
        }
    }
}
