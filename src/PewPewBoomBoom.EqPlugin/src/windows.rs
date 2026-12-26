//! The parts of Windows' audio engine interface that the plug-in uses, as in audioenginebaseapo.h and unknwn.h.
//! Method order is the vtable order.
use std::ffi::c_void;

pub type Pointer = *mut c_void;
pub type Status = i32;

pub const S_OK: Status = 0;
pub const S_FALSE: Status = 1;
pub const E_NOINTERFACE: Status = 0x8000_4002_u32 as i32;
pub const E_POINTER: Status = 0x8000_4003_u32 as i32;
pub const E_OUTOFMEMORY: Status = 0x8007_000E_u32 as i32;
pub const E_INVALIDARG: Status = 0x8007_0057_u32 as i32;
pub const CLASS_E_NOAGGREGATION: Status = 0x8004_0110_u32 as i32;
pub const CLASS_E_CLASSNOTAVAILABLE: Status = 0x8004_0111_u32 as i32;

#[repr(C)]
#[derive(Clone, Copy, PartialEq, Eq, Debug, Default)]
pub struct Guid(u32, u16, u16, [u8; 8]);

impl Guid {
    /// From the digits of the written form.
    pub const fn new(digits: u128) -> Self {
        Self((digits >> 96) as u32, (digits >> 80) as u16, (digits >> 64) as u16, (digits as u64).to_be_bytes())
    }
}

pub const IID_UNKNOWN: Guid = Guid::new(0x00000000_0000_0000_c000_000000000046);
pub const IID_CLASS_FACTORY: Guid = Guid::new(0x00000001_0000_0000_c000_000000000046);
pub const IID_APO: Guid = Guid::new(0xfd7f2b29_24d0_4b5c_b177_592c39f9ca10);
pub const IID_APO_RT: Guid = Guid::new(0x9e1d6a6d_ddbc_4e95_a4c7_ad64ba37846c);
pub const IID_APO_CONFIGURATION: Guid = Guid::new(0x0e5ed805_aba6_49c3_8f9a_2b8c889c4fa8);
pub const IID_SYSTEM_EFFECTS: Guid = Guid::new(0x5fa00f27_add6_499a_8a9d_6b98521fa75b);
pub const IID_SYSTEM_EFFECTS_2: Guid = Guid::new(0xbafe99d2_7436_44ce_9e0e_4d89afbfff56);

/// KSDATAFORMAT_SUBTYPE_IEEE_FLOAT.
pub const FLOAT: Guid = Guid::new(0x00000003_0000_0010_8000_00aa00389b71);

#[repr(C)]
pub struct Unknown {
    pub query: unsafe extern "system" fn(Pointer, *const Guid, *mut Pointer) -> Status,
    pub add_ref: unsafe extern "system" fn(Pointer) -> u32,
    pub release: unsafe extern "system" fn(Pointer) -> u32,
}

#[repr(C)]
pub struct ClassFactory {
    pub unknown: Unknown,
    pub create: unsafe extern "system" fn(Pointer, Pointer, *const Guid, *mut Pointer) -> Status,
    pub lock_server: unsafe extern "system" fn(Pointer, i32) -> Status,
}

pub type Negotiate = unsafe extern "system" fn(Pointer, Pointer, Pointer, *mut Pointer) -> Status;

#[repr(C)]
pub struct Apo {
    pub unknown: Unknown,
    pub reset: unsafe extern "system" fn(Pointer) -> Status,
    pub latency: unsafe extern "system" fn(Pointer, *mut i64) -> Status,
    pub properties: unsafe extern "system" fn(Pointer, *mut *mut Properties) -> Status,
    pub initialize: unsafe extern "system" fn(Pointer, u32, *const u8) -> Status,
    pub is_input_supported: Negotiate,
    pub is_output_supported: Negotiate,
    pub channel_count: unsafe extern "system" fn(Pointer, *mut u32) -> Status,
}

#[repr(C)]
pub struct ApoRt {
    pub unknown: Unknown,
    pub process: unsafe extern "system" fn(Pointer, u32, *const *const Buffer, u32, *const *mut Buffer),
    pub input_frames: unsafe extern "system" fn(Pointer, u32) -> u32,
    pub output_frames: unsafe extern "system" fn(Pointer, u32) -> u32,
}

#[repr(C)]
pub struct ApoConfiguration {
    pub unknown: Unknown,
    pub lock: unsafe extern "system" fn(Pointer, u32, *const *const Connection, u32, *const *const Connection) -> Status,
    pub unlock: unsafe extern "system" fn(Pointer) -> Status,
}

/// IAudioSystemEffects has no methods, so its second version serves both.
#[repr(C)]
pub struct SystemEffects2 {
    pub unknown: Unknown,
    pub effects: unsafe extern "system" fn(Pointer, *mut *mut Guid, *mut u32, Pointer) -> Status,
}

#[repr(C)]
pub struct MediaType {
    pub unknown: Unknown,
    pub is_compressed: unsafe extern "system" fn(Pointer, *mut i32) -> Status,
    pub is_equal: unsafe extern "system" fn(Pointer, Pointer, *mut u32) -> Status,
    pub uncompressed: unsafe extern "system" fn(Pointer, *mut Format) -> Status,
    pub format: unsafe extern "system" fn(Pointer) -> *const c_void,
}

/// UNCOMPRESSEDAUDIOFORMAT.
#[repr(C)]
#[derive(Clone, Copy, Default, Debug)]
pub struct Format {
    pub kind: Guid,
    pub channels: u32,
    pub bytes_per_sample: u32,
    pub valid_bits: u32,
    pub rate: f32,
    pub channel_mask: u32,
}

/// APO_CONNECTION_DESCRIPTOR.
#[repr(C)]
pub struct Connection {
    pub kind: i32,
    pub buffer: usize,
    pub max_frames: u32,
    pub format: Pointer,
    pub signature: u32,
}

/// APO_CONNECTION_PROPERTY.
#[repr(C)]
pub struct Buffer {
    pub samples: usize,
    pub frames: u32,
    pub state: i32,
    pub signature: u32,
}

/// The buffer holds sound. Otherwise it is broken or silent, and its samples mean nothing.
pub const BUFFER_VALID: i32 = 1;

/// APO_REG_PROPERTIES.
#[repr(C)]
pub struct Properties {
    pub class: Guid,
    pub flags: u32,
    pub name: [u16; 256],
    pub copyright: [u16; 256],
    pub major_version: u32,
    pub minor_version: u32,
    pub min_inputs: u32,
    pub max_inputs: u32,
    pub min_outputs: u32,
    pub max_outputs: u32,
    pub max_instances: u32,
    pub interface_count: u32,
    pub interfaces: [Guid; 1],
}

/// Works in place, and needs the same channels, rate and sample size on both sides.
pub const APO_FLAGS: u32 = 1 | 2 | 4 | 8;

/// Calls a COM object.
///
/// # Safety
/// `object` is a live COM object.
pub unsafe fn unknown<'a>(object: Pointer) -> &'a Unknown {
    unsafe { &**object.cast::<*const Unknown>() }
}

/// Takes a COM object as a media type.
///
/// # Safety
/// `object` is a live IAudioMediaType.
pub unsafe fn format_of(object: Pointer) -> Result<Format, Status> {
    let mut format = Format::default();
    let status = unsafe { ((**object.cast::<*const MediaType>()).uncompressed)(object, &mut format) };
    if status < 0 { Err(status) } else { Ok(format) }
}

#[link(name = "ole32")]
unsafe extern "system" {
    pub fn CoTaskMemAlloc(size: usize) -> Pointer;
}

#[link(name = "kernel32")]
unsafe extern "system" {
    pub fn GetTickCount64() -> u64;
    pub fn CreateFileMappingW(file: Pointer, security: Pointer, protection: u32, size_high: u32, size_low: u32, name: *const u16) -> Pointer;
    pub fn MapViewOfFile(mapping: Pointer, access: u32, offset_high: u32, offset_low: u32, size: usize) -> Pointer;
    pub fn VirtualLock(address: Pointer, size: usize) -> i32;
    pub fn CloseHandle(handle: Pointer) -> i32;
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_guid_is_laid_out_like_windows_does() {
        assert_eq!(IID_APO, Guid(0xfd7f2b29, 0x24d0, 0x4b5c, [0xb1, 0x77, 0x59, 0x2c, 0x39, 0xf9, 0xca, 0x10]));
    }

    #[test]
    fn structures_have_the_sizes_of_the_headers() {
        assert_eq!((size_of::<Format>(), size_of::<Connection>(), size_of::<Buffer>()), (36, 40, 24));
        assert_eq!((size_of::<Properties>(), size_of::<Apo>(), size_of::<ApoRt>()), (1092, 80, 48));
    }
}
