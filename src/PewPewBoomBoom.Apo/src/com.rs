use std::cell::UnsafeCell;
use std::ffi::c_void;
use std::mem::{offset_of, size_of};
use std::ptr;
use std::sync::atomic::{AtomicU32, Ordering};

use crate::dsp::{ChannelProcessor, MAX_AUDIO_CHANNELS};
use crate::shm::{CHANNEL_COUNT, GetTickCount64, ShmMapping, UNASSIGNED_CHANNEL, fnv1a_64_lowercase};

pub const S_OK: i32 = 0;
pub const S_FALSE: i32 = 1;
pub const E_NOINTERFACE: i32 = 0x8000_4002u32 as i32;
pub const E_POINTER: i32 = 0x8000_4003u32 as i32;
pub const E_INVALIDARG: i32 = 0x8007_0057u32 as i32;
pub const E_OUTOFMEMORY: i32 = 0x8007_000Eu32 as i32;
pub const CLASS_E_NOAGGREGATION: i32 = 0x8004_0110u32 as i32;
pub const CLASS_E_CLASSNOTAVAILABLE: i32 = 0x8004_0111u32 as i32;

pub const APOERR_ALREADY_INITIALIZED: i32 = 0x887D_0001u32 as i32;
pub const APOERR_NOT_INITIALIZED: i32 = 0x887D_0002u32 as i32;
pub const APOERR_ALREADY_LOCKED: i32 = 0x887D_0003u32 as i32;
pub const APOERR_NOT_LOCKED: i32 = 0x887D_0004u32 as i32;
pub const APOERR_FORMAT_NOT_SUPPORTED: i32 = 0x887D_0005u32 as i32;

pub const BUFFER_INVALID: u32 = 0;
pub const BUFFER_VALID: u32 = 1;
pub const BUFFER_SILENT: u32 = 2;

const APO_FLAG_INPLACE: u32 = 0x1;
const APO_FLAG_SAMPLESPERFRAME_MUST_MATCH: u32 = 0x2;
const APO_FLAG_FRAMESPERSECOND_MUST_MATCH: u32 = 0x4;
const APO_FLAG_BITSPERSAMPLE_MUST_MATCH: u32 = 0x8;
const APO_FLAGS: u32 = APO_FLAG_INPLACE
    | APO_FLAG_SAMPLESPERFRAME_MUST_MATCH
    | APO_FLAG_FRAMESPERSECOND_MUST_MATCH
    | APO_FLAG_BITSPERSAMPLE_MUST_MATCH;

const WAVE_FORMAT_IEEE_FLOAT: u16 = 3;
const WAVE_FORMAT_EXTENSIBLE: u16 = 0xFFFE;
const VT_LPWSTR: u16 = 31;

#[repr(C)]
#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub struct Guid {
    pub data1: u32,
    pub data2: u16,
    pub data3: u16,
    pub data4: [u8; 8],
}

impl Guid {
    pub const fn from_u128_fields(d1: u32, d2: u16, d3: u16, d4: [u8; 8]) -> Self {
        Self {
            data1: d1,
            data2: d2,
            data3: d3,
            data4: d4,
        }
    }
}

pub const CLSID_PEWPEWBOOMBOOM_APO: Guid = Guid::from_u128_fields(
    0x7E4C_9A12,
    0x8B35,
    0x4F1D,
    [0x9C, 0x64, 0x2A, 0x8D, 0x5E, 0x1F, 0x3B, 0x09],
);

pub const IID_IUNKNOWN: Guid = Guid::from_u128_fields(
    0x0000_0000,
    0x0000,
    0x0000,
    [0xC0, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x46],
);
pub const IID_ICLASS_FACTORY: Guid = Guid::from_u128_fields(
    0x0000_0001,
    0x0000,
    0x0000,
    [0xC0, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x46],
);
pub const IID_IAUDIO_PROCESSING_OBJECT: Guid = Guid::from_u128_fields(
    0xFD7F_2B29,
    0x24D0,
    0x4B5C,
    [0xB1, 0x77, 0x59, 0x2C, 0x39, 0xF9, 0xCA, 0x10],
);
pub const IID_IAUDIO_PROCESSING_OBJECT_RT: Guid = Guid::from_u128_fields(
    0x9E1D_6A6D,
    0xDDBC,
    0x4E95,
    [0xA4, 0xC7, 0xAD, 0x64, 0xBA, 0x37, 0x84, 0x6C],
);
pub const IID_IAUDIO_PROCESSING_OBJECT_CONFIGURATION: Guid = Guid::from_u128_fields(
    0x0E5E_D805,
    0xABA6,
    0x49C3,
    [0x8F, 0x9A, 0x2B, 0x8C, 0x88, 0x9C, 0x4F, 0xA8],
);
pub const IID_IAUDIO_SYSTEM_EFFECTS: Guid = Guid::from_u128_fields(
    0x5FA0_0F27,
    0xADD6,
    0x499A,
    [0x8A, 0x9D, 0x6B, 0x98, 0x52, 0x1F, 0xA7, 0x5B],
);
pub const IID_IAUDIO_SYSTEM_EFFECTS2: Guid = Guid::from_u128_fields(
    0xBAFE_99D2,
    0x7436,
    0x44CE,
    [0x9E, 0x0E, 0x4D, 0x89, 0xAF, 0xBF, 0xFF, 0x56],
);
const KSDATAFORMAT_SUBTYPE_IEEE_FLOAT: Guid = Guid::from_u128_fields(
    0x0000_0003,
    0x0000,
    0x0010,
    [0x80, 0x00, 0x00, 0xAA, 0x00, 0x38, 0x9B, 0x71],
);

#[repr(C)]
#[derive(Clone, Copy)]
struct PropertyKey {
    fmtid: Guid,
    pid: u32,
}

const PKEY_AUDIO_ENDPOINT_GUID: PropertyKey = PropertyKey {
    fmtid: Guid::from_u128_fields(
        0x1DA5_D803,
        0xD492,
        0x4EDD,
        [0x8C, 0x23, 0xE0, 0xC0, 0xFF, 0xEE, 0x7F, 0x0E],
    ),
    pid: 4,
};

#[repr(C)]
struct PropVariant {
    vt: u16,
    reserved1: u16,
    reserved2: u16,
    reserved3: u16,
    ptr_val: *const u16,
    pad: u64,
}

#[repr(C)]
struct WaveFormatEx {
    w_format_tag: u16,
    n_channels: u16,
    n_samples_per_sec: u32,
    n_avg_bytes_per_sec: u32,
    n_block_align: u16,
    w_bits_per_sample: u16,
    cb_size: u16,
}

#[repr(C)]
struct WaveFormatExtensible {
    format: WaveFormatEx,
    w_valid_bits_per_sample: u16,
    dw_channel_mask: u32,
    sub_format: Guid,
}

#[repr(C)]
pub struct ApoConnectionProperty {
    pub p_buffer: usize,
    pub u32_valid_frame_count: u32,
    pub u32_buffer_flags: u32,
    pub u32_signature: u32,
}

#[repr(C)]
pub struct ApoConnectionDescriptor {
    pub buffer_type: u32,
    pub p_buffer: usize,
    pub u32_max_frame_count: u32,
    pub p_format: *mut AudioMediaType,
    pub u32_signature: u32,
}

#[repr(C)]
struct ApoRegPropertiesHeader {
    clsid: Guid,
    flags: u32,
    sz_friendly_name: [u16; 256],
    sz_copyright_info: [u16; 256],
    u32_major_version: u32,
    u32_minor_version: u32,
    u32_min_input_connections: u32,
    u32_max_input_connections: u32,
    u32_min_output_connections: u32,
    u32_max_output_connections: u32,
    u32_max_instances: u32,
    u32_num_apo_interfaces: u32,
}

#[repr(C)]
struct ApoInitBaseStruct {
    cb_size: u32,
    clsid: Guid,
}

#[repr(C)]
struct ApoInitSystemEffects {
    apo_init: ApoInitBaseStruct,
    p_apo_endpoint_properties: *mut PropertyStore,
}

#[repr(C)]
pub struct AudioMediaType {
    lp_vtbl: *const IAudioMediaTypeVtbl,
}

#[repr(C)]
struct IAudioMediaTypeVtbl {
    query_interface: unsafe extern "system" fn(*mut c_void, *const Guid, *mut *mut c_void) -> i32,
    add_ref: unsafe extern "system" fn(*mut c_void) -> u32,
    release: unsafe extern "system" fn(*mut c_void) -> u32,
    is_compressed_format: unsafe extern "system" fn(*mut AudioMediaType, *mut i32) -> i32,
    is_equal: unsafe extern "system" fn(*mut AudioMediaType, *mut AudioMediaType, *mut u32) -> i32,
    get_audio_format: unsafe extern "system" fn(*mut AudioMediaType) -> *const WaveFormatEx,
    get_uncompressed_audio_format: unsafe extern "system" fn(*mut AudioMediaType, *mut c_void) -> i32,
}

#[repr(C)]
struct PropertyStore {
    lp_vtbl: *const IPropertyStoreVtbl,
}

#[repr(C)]
struct IPropertyStoreVtbl {
    query_interface: unsafe extern "system" fn(*mut c_void, *const Guid, *mut *mut c_void) -> i32,
    add_ref: unsafe extern "system" fn(*mut c_void) -> u32,
    release: unsafe extern "system" fn(*mut c_void) -> u32,
    get_count: unsafe extern "system" fn(*mut PropertyStore, *mut u32) -> i32,
    get_at: unsafe extern "system" fn(*mut PropertyStore, u32, *mut PropertyKey) -> i32,
    get_value: unsafe extern "system" fn(*mut PropertyStore, *const PropertyKey, *mut PropVariant) -> i32,
    set_value: unsafe extern "system" fn(*mut PropertyStore, *const PropertyKey, *const PropVariant) -> i32,
    commit: unsafe extern "system" fn(*mut PropertyStore) -> i32,
}

#[repr(C)]
struct IAudioProcessingObjectVtbl {
    query_interface: unsafe extern "system" fn(*mut c_void, *const Guid, *mut *mut c_void) -> i32,
    add_ref: unsafe extern "system" fn(*mut c_void) -> u32,
    release: unsafe extern "system" fn(*mut c_void) -> u32,
    reset: unsafe extern "system" fn(*mut c_void) -> i32,
    get_latency: unsafe extern "system" fn(*mut c_void, *mut i64) -> i32,
    get_registration_properties: unsafe extern "system" fn(*mut c_void, *mut *mut c_void) -> i32,
    initialize: unsafe extern "system" fn(*mut c_void, u32, *const u8) -> i32,
    is_input_format_supported:
        unsafe extern "system" fn(*mut c_void, *mut AudioMediaType, *mut AudioMediaType, *mut *mut AudioMediaType) -> i32,
    is_output_format_supported:
        unsafe extern "system" fn(*mut c_void, *mut AudioMediaType, *mut AudioMediaType, *mut *mut AudioMediaType) -> i32,
    get_input_channel_count: unsafe extern "system" fn(*mut c_void, *mut u32) -> i32,
}

#[repr(C)]
struct IAudioProcessingObjectRTVtbl {
    query_interface: unsafe extern "system" fn(*mut c_void, *const Guid, *mut *mut c_void) -> i32,
    add_ref: unsafe extern "system" fn(*mut c_void) -> u32,
    release: unsafe extern "system" fn(*mut c_void) -> u32,
    apo_process:
        unsafe extern "system" fn(*mut c_void, u32, *mut *mut ApoConnectionProperty, u32, *mut *mut ApoConnectionProperty),
    calc_input_frames: unsafe extern "system" fn(*mut c_void, u32) -> u32,
    calc_output_frames: unsafe extern "system" fn(*mut c_void, u32) -> u32,
}

#[repr(C)]
struct IAudioProcessingObjectConfigurationVtbl {
    query_interface: unsafe extern "system" fn(*mut c_void, *const Guid, *mut *mut c_void) -> i32,
    add_ref: unsafe extern "system" fn(*mut c_void) -> u32,
    release: unsafe extern "system" fn(*mut c_void) -> u32,
    lock_for_process:
        unsafe extern "system" fn(*mut c_void, u32, *mut *mut ApoConnectionDescriptor, u32, *mut *mut ApoConnectionDescriptor) -> i32,
    unlock_for_process: unsafe extern "system" fn(*mut c_void) -> i32,
}

#[repr(C)]
struct IAudioSystemEffectsVtbl {
    query_interface: unsafe extern "system" fn(*mut c_void, *const Guid, *mut *mut c_void) -> i32,
    add_ref: unsafe extern "system" fn(*mut c_void) -> u32,
    release: unsafe extern "system" fn(*mut c_void) -> u32,
}

#[repr(C)]
struct IAudioSystemEffects2Vtbl {
    query_interface: unsafe extern "system" fn(*mut c_void, *const Guid, *mut *mut c_void) -> i32,
    add_ref: unsafe extern "system" fn(*mut c_void) -> u32,
    release: unsafe extern "system" fn(*mut c_void) -> u32,
    get_effects_list: unsafe extern "system" fn(*mut c_void, *mut *mut Guid, *mut u32, *mut c_void) -> i32,
}

#[repr(C)]
struct IClassFactoryVtbl {
    query_interface: unsafe extern "system" fn(*mut c_void, *const Guid, *mut *mut c_void) -> i32,
    add_ref: unsafe extern "system" fn(*mut c_void) -> u32,
    release: unsafe extern "system" fn(*mut c_void) -> u32,
    create_instance: unsafe extern "system" fn(*mut c_void, *mut c_void, *const Guid, *mut *mut c_void) -> i32,
    lock_server: unsafe extern "system" fn(*mut c_void, i32) -> i32,
}

#[link(name = "ole32")]
unsafe extern "system" {
    fn CoTaskMemAlloc(cb: usize) -> *mut c_void;
    fn PropVariantClear(pvar: *mut PropVariant) -> i32;
}

static ACTIVE_OBJECTS: AtomicU32 = AtomicU32::new(0);
static SERVER_LOCKS: AtomicU32 = AtomicU32::new(0);

struct ApoState {
    initialized: bool,
    locked: bool,
    endpoint_hash: u64,
    sample_rate: u32,
    channels: u32,
    shm: Option<ShmMapping>,
    slot_idx: Option<usize>,
    last_channel: u32,
    last_seq: u32,
    processor: ChannelProcessor,
}

impl ApoState {
    const fn new() -> Self {
        Self {
            initialized: false,
            locked: false,
            endpoint_hash: 0,
            sample_rate: 48_000,
            channels: 2,
            shm: None,
            slot_idx: None,
            last_channel: UNASSIGNED_CHANNEL,
            last_seq: u32::MAX,
            processor: ChannelProcessor::new(),
        }
    }
}

#[repr(C)]
struct EqApoObject {
    vtbl_apo: *const IAudioProcessingObjectVtbl,
    vtbl_rt: *const IAudioProcessingObjectRTVtbl,
    vtbl_cfg: *const IAudioProcessingObjectConfigurationVtbl,
    vtbl_sysfx: *const IAudioSystemEffectsVtbl,
    vtbl_sysfx2: *const IAudioSystemEffects2Vtbl,
    ref_count: AtomicU32,
    state: UnsafeCell<ApoState>,
}

const APO_VTBL: IAudioProcessingObjectVtbl = IAudioProcessingObjectVtbl {
    query_interface: qi_apo,
    add_ref: add_ref_apo,
    release: release_apo,
    reset: apo_reset,
    get_latency: apo_get_latency,
    get_registration_properties: apo_get_registration_properties,
    initialize: apo_initialize,
    is_input_format_supported: apo_is_format_supported,
    is_output_format_supported: apo_is_format_supported,
    get_input_channel_count: apo_get_input_channel_count,
};

const RT_VTBL: IAudioProcessingObjectRTVtbl = IAudioProcessingObjectRTVtbl {
    query_interface: qi_rt,
    add_ref: add_ref_rt,
    release: release_rt,
    apo_process: rt_apo_process,
    calc_input_frames: rt_calc_frames,
    calc_output_frames: rt_calc_frames,
};

const CFG_VTBL: IAudioProcessingObjectConfigurationVtbl = IAudioProcessingObjectConfigurationVtbl {
    query_interface: qi_cfg,
    add_ref: add_ref_cfg,
    release: release_cfg,
    lock_for_process: cfg_lock_for_process,
    unlock_for_process: cfg_unlock_for_process,
};

const SYSFX_VTBL: IAudioSystemEffectsVtbl = IAudioSystemEffectsVtbl {
    query_interface: qi_sysfx,
    add_ref: add_ref_sysfx,
    release: release_sysfx,
};

const SYSFX2_VTBL: IAudioSystemEffects2Vtbl = IAudioSystemEffects2Vtbl {
    query_interface: qi_sysfx2,
    add_ref: add_ref_sysfx2,
    release: release_sysfx2,
    get_effects_list: sysfx2_get_effects_list,
};

#[inline]
unsafe fn obj_from_offset(this: *mut c_void, offset: usize) -> *mut EqApoObject {
    unsafe { (this as *mut u8).sub(offset) as *mut EqApoObject }
}

unsafe fn query_interface_obj(obj: *mut EqApoObject, riid: *const Guid, ppv: *mut *mut c_void) -> i32 {
    if ppv.is_null() {
        return E_POINTER;
    }
    unsafe { *ppv = ptr::null_mut() };
    if riid.is_null() {
        return E_INVALIDARG;
    }

    let iid = unsafe { *riid };
    let target = if iid == IID_IUNKNOWN || iid == IID_IAUDIO_PROCESSING_OBJECT {
        unsafe { (obj as *mut u8).add(offset_of!(EqApoObject, vtbl_apo)) as *mut c_void }
    } else if iid == IID_IAUDIO_PROCESSING_OBJECT_RT {
        unsafe { (obj as *mut u8).add(offset_of!(EqApoObject, vtbl_rt)) as *mut c_void }
    } else if iid == IID_IAUDIO_PROCESSING_OBJECT_CONFIGURATION {
        unsafe { (obj as *mut u8).add(offset_of!(EqApoObject, vtbl_cfg)) as *mut c_void }
    } else if iid == IID_IAUDIO_SYSTEM_EFFECTS {
        unsafe { (obj as *mut u8).add(offset_of!(EqApoObject, vtbl_sysfx)) as *mut c_void }
    } else if iid == IID_IAUDIO_SYSTEM_EFFECTS2 {
        unsafe { (obj as *mut u8).add(offset_of!(EqApoObject, vtbl_sysfx2)) as *mut c_void }
    } else {
        return E_NOINTERFACE;
    };

    unsafe {
        (*obj).ref_count.fetch_add(1, Ordering::Relaxed);
        *ppv = target;
    }
    S_OK
}

unsafe fn add_ref_obj(obj: *mut EqApoObject) -> u32 {
    unsafe { (*obj).ref_count.fetch_add(1, Ordering::Relaxed) + 1 }
}

unsafe fn release_obj(obj: *mut EqApoObject) -> u32 {
    let prev = unsafe { (*obj).ref_count.fetch_sub(1, Ordering::AcqRel) };
    if prev == 1 {
        unsafe {
            let state = &mut *(*obj).state.get();
            if let (Some(shm), Some(slot)) = (state.shm.as_ref(), state.slot_idx.take()) {
                shm.release_stream_slot(slot);
            }
            drop(Box::from_raw(obj));
        }
        ACTIVE_OBJECTS.fetch_sub(1, Ordering::AcqRel);
    }
    prev - 1
}

macro_rules! impl_thunk {
    ($qi:ident, $add:ident, $rel:ident, $field:ident) => {
        unsafe extern "system" fn $qi(this: *mut c_void, riid: *const Guid, ppv: *mut *mut c_void) -> i32 {
            unsafe { query_interface_obj(obj_from_offset(this, offset_of!(EqApoObject, $field)), riid, ppv) }
        }
        unsafe extern "system" fn $add(this: *mut c_void) -> u32 {
            unsafe { add_ref_obj(obj_from_offset(this, offset_of!(EqApoObject, $field))) }
        }
        unsafe extern "system" fn $rel(this: *mut c_void) -> u32 {
            unsafe { release_obj(obj_from_offset(this, offset_of!(EqApoObject, $field))) }
        }
    };
}

impl_thunk!(qi_apo, add_ref_apo, release_apo, vtbl_apo);
impl_thunk!(qi_rt, add_ref_rt, release_rt, vtbl_rt);
impl_thunk!(qi_cfg, add_ref_cfg, release_cfg, vtbl_cfg);
impl_thunk!(qi_sysfx, add_ref_sysfx, release_sysfx, vtbl_sysfx);
impl_thunk!(qi_sysfx2, add_ref_sysfx2, release_sysfx2, vtbl_sysfx2);

unsafe extern "system" fn apo_reset(this: *mut c_void) -> i32 {
    let obj = unsafe { obj_from_offset(this, offset_of!(EqApoObject, vtbl_apo)) };
    let state = unsafe { &mut *(*obj).state.get() };
    state.processor.reset(state.sample_rate);
    state.last_seq = u32::MAX;
    S_OK
}

unsafe extern "system" fn apo_get_latency(_this: *mut c_void, p_time: *mut i64) -> i32 {
    if p_time.is_null() {
        return E_POINTER;
    }
    unsafe { *p_time = 0 };
    S_OK
}

fn copy_wide(dst: &mut [u16; 256], s: &str) {
    let mut i = 0;
    for unit in s.encode_utf16() {
        if i >= 255 {
            break;
        }
        dst[i] = unit;
        i += 1;
    }
    dst[i] = 0;
}

unsafe extern "system" fn apo_get_registration_properties(_this: *mut c_void, pp_reg_props: *mut *mut c_void) -> i32 {
    if pp_reg_props.is_null() {
        return E_POINTER;
    }
    let iids = [
        IID_IAUDIO_PROCESSING_OBJECT,
        IID_IAUDIO_PROCESSING_OBJECT_RT,
        IID_IAUDIO_PROCESSING_OBJECT_CONFIGURATION,
        IID_IAUDIO_SYSTEM_EFFECTS,
        IID_IAUDIO_SYSTEM_EFFECTS2,
    ];
    let total = size_of::<ApoRegPropertiesHeader>() + (iids.len() * size_of::<Guid>());
    let mem = unsafe { CoTaskMemAlloc(total) };
    if mem.is_null() {
        return E_OUTOFMEMORY;
    }
    unsafe {
        ptr::write_bytes(mem as *mut u8, 0, total);
        let hdr = mem as *mut ApoRegPropertiesHeader;
        (*hdr).clsid = CLSID_PEWPEWBOOMBOOM_APO;
        (*hdr).flags = APO_FLAGS;
        copy_wide(&mut (*hdr).sz_friendly_name, "PewPewBoomBoom EQ APO");
        copy_wide(&mut (*hdr).sz_copyright_info, "PewPewBoomBoom");
        (*hdr).u32_major_version = 1;
        (*hdr).u32_minor_version = 0;
        (*hdr).u32_min_input_connections = 1;
        (*hdr).u32_max_input_connections = 1;
        (*hdr).u32_min_output_connections = 1;
        (*hdr).u32_max_output_connections = 1;
        (*hdr).u32_max_instances = 0xFFFF_FFFF;
        (*hdr).u32_num_apo_interfaces = iids.len() as u32;
        let list = (mem as *mut u8).add(size_of::<ApoRegPropertiesHeader>()) as *mut Guid;
        ptr::copy_nonoverlapping(iids.as_ptr(), list, iids.len());
        *pp_reg_props = mem;
    }
    S_OK
}

unsafe fn read_endpoint_hash(store: *mut PropertyStore) -> u64 {
    if store.is_null() {
        return 0;
    }
    unsafe {
        let mut var = PropVariant {
            vt: 0,
            reserved1: 0,
            reserved2: 0,
            reserved3: 0,
            ptr_val: ptr::null(),
            pad: 0,
        };
        let hr = ((*(*store).lp_vtbl).get_value)(store, &PKEY_AUDIO_ENDPOINT_GUID, &mut var);
        let mut hash = 0;
        if hr >= 0 && var.vt == VT_LPWSTR && !var.ptr_val.is_null() {
            let mut len = 0usize;
            while len < 128 && *var.ptr_val.add(len) != 0 {
                len += 1;
            }
            let slice = std::slice::from_raw_parts(var.ptr_val, len);
            let s = String::from_utf16_lossy(slice);
            hash = fnv1a_64_lowercase(&s);
        }
        PropVariantClear(&mut var);
        hash
    }
}

unsafe extern "system" fn apo_initialize(this: *mut c_void, cb_data_size: u32, pby_data: *const u8) -> i32 {
    let obj = unsafe { obj_from_offset(this, offset_of!(EqApoObject, vtbl_apo)) };
    let state = unsafe { &mut *(*obj).state.get() };
    if state.initialized {
        return APOERR_ALREADY_INITIALIZED;
    }
    if pby_data.is_null() {
        return E_POINTER;
    }
    if (cb_data_size as usize) < size_of::<ApoInitBaseStruct>() {
        return E_INVALIDARG;
    }

    if (cb_data_size as usize) >= size_of::<ApoInitSystemEffects>() {
        let init = unsafe { &*(pby_data as *const ApoInitSystemEffects) };
        state.endpoint_hash = unsafe { read_endpoint_hash(init.p_apo_endpoint_properties) };
    }

    state.initialized = true;
    S_OK
}

unsafe fn parse_supported_float_format(media_type: *mut AudioMediaType) -> Option<(u32, u32)> {
    if media_type.is_null() {
        return None;
    }
    let fmt = unsafe { ((*(*media_type).lp_vtbl).get_audio_format)(media_type) };
    if fmt.is_null() {
        return None;
    }
    let f = unsafe { &*fmt };
    let is_float = if f.w_format_tag == WAVE_FORMAT_IEEE_FLOAT {
        true
    } else if f.w_format_tag == WAVE_FORMAT_EXTENSIBLE && f.cb_size >= 22 {
        let ext = unsafe { &*(fmt as *const WaveFormatExtensible) };
        ext.sub_format == KSDATAFORMAT_SUBTYPE_IEEE_FLOAT
    } else {
        false
    };

    if !is_float
        || f.w_bits_per_sample != 32
        || f.n_channels == 0
        || (f.n_channels as usize) > MAX_AUDIO_CHANNELS
        || f.n_samples_per_sec < 8_000
        || f.n_samples_per_sec > 384_000
    {
        return None;
    }
    Some((f.n_samples_per_sec, f.n_channels as u32))
}

unsafe extern "system" fn apo_is_format_supported(
    _this: *mut c_void,
    p_opposite_format: *mut AudioMediaType,
    p_requested_format: *mut AudioMediaType,
    pp_supported_format: *mut *mut AudioMediaType,
) -> i32 {
    if pp_supported_format.is_null() {
        return E_POINTER;
    }
    unsafe { *pp_supported_format = ptr::null_mut() };
    if p_requested_format.is_null() {
        return E_POINTER;
    }

    let Some(req) = (unsafe { parse_supported_float_format(p_requested_format) }) else {
        return APOERR_FORMAT_NOT_SUPPORTED;
    };

    if !p_opposite_format.is_null() {
        let Some(opp) = (unsafe { parse_supported_float_format(p_opposite_format) }) else {
            return APOERR_FORMAT_NOT_SUPPORTED;
        };
        if req != opp {
            return APOERR_FORMAT_NOT_SUPPORTED;
        }
    }

    unsafe {
        ((*(*p_requested_format).lp_vtbl).add_ref)(p_requested_format as *mut c_void);
        *pp_supported_format = p_requested_format;
    }
    S_OK
}

unsafe extern "system" fn apo_get_input_channel_count(this: *mut c_void, pu32_channel_count: *mut u32) -> i32 {
    if pu32_channel_count.is_null() {
        return E_POINTER;
    }
    let obj = unsafe { obj_from_offset(this, offset_of!(EqApoObject, vtbl_apo)) };
    let state = unsafe { &*(*obj).state.get() };
    unsafe { *pu32_channel_count = state.channels };
    S_OK
}

unsafe extern "system" fn cfg_lock_for_process(
    this: *mut c_void,
    u32_num_input_connections: u32,
    pp_input_connections: *mut *mut ApoConnectionDescriptor,
    u32_num_output_connections: u32,
    pp_output_connections: *mut *mut ApoConnectionDescriptor,
) -> i32 {
    let obj = unsafe { obj_from_offset(this, offset_of!(EqApoObject, vtbl_cfg)) };
    let state = unsafe { &mut *(*obj).state.get() };
    if !state.initialized {
        return APOERR_NOT_INITIALIZED;
    }
    if state.locked {
        return APOERR_ALREADY_LOCKED;
    }
    if u32_num_input_connections != 1 || u32_num_output_connections != 1 {
        return E_INVALIDARG;
    }
    if pp_input_connections.is_null() || pp_output_connections.is_null() {
        return E_POINTER;
    }

    let in_desc = unsafe { *pp_input_connections };
    let out_desc = unsafe { *pp_output_connections };
    if in_desc.is_null() || out_desc.is_null() {
        return E_POINTER;
    }

    let Some((sr, ch)) = (unsafe { parse_supported_float_format((*in_desc).p_format) }) else {
        return APOERR_FORMAT_NOT_SUPPORTED;
    };
    let Some((out_sr, out_ch)) = (unsafe { parse_supported_float_format((*out_desc).p_format) }) else {
        return APOERR_FORMAT_NOT_SUPPORTED;
    };
    if sr != out_sr || ch != out_ch {
        return APOERR_FORMAT_NOT_SUPPORTED;
    }

    state.sample_rate = sr;
    state.channels = ch;
    state.processor.reset(sr);
    state.last_channel = UNASSIGNED_CHANNEL;
    state.last_seq = u32::MAX;

    if state.shm.is_none() {
        state.shm = ShmMapping::open_default();
    }
    if let Some(shm) = state.shm.as_ref() {
        state.slot_idx = shm.claim_stream_slot(state.endpoint_hash, sr, ch);
    }

    state.locked = true;
    S_OK
}

unsafe extern "system" fn cfg_unlock_for_process(this: *mut c_void) -> i32 {
    let obj = unsafe { obj_from_offset(this, offset_of!(EqApoObject, vtbl_cfg)) };
    let state = unsafe { &mut *(*obj).state.get() };
    if !state.locked {
        return APOERR_NOT_LOCKED;
    }
    if let (Some(shm), Some(slot)) = (state.shm.as_ref(), state.slot_idx.take()) {
        shm.release_stream_slot(slot);
    }
    state.locked = false;
    state.last_channel = UNASSIGNED_CHANNEL;
    state.last_seq = u32::MAX;
    S_OK
}

unsafe extern "system" fn rt_apo_process(
    this: *mut c_void,
    u32_num_input_connections: u32,
    pp_input_connections: *mut *mut ApoConnectionProperty,
    u32_num_output_connections: u32,
    pp_output_connections: *mut *mut ApoConnectionProperty,
) {
    if u32_num_input_connections != 1
        || u32_num_output_connections != 1
        || pp_input_connections.is_null()
        || pp_output_connections.is_null()
    {
        return;
    }

    let in_prop = unsafe { *pp_input_connections };
    let out_prop = unsafe { *pp_output_connections };
    if in_prop.is_null() || out_prop.is_null() {
        return;
    }

    let obj = unsafe { obj_from_offset(this, offset_of!(EqApoObject, vtbl_rt)) };
    let state = unsafe { &mut *(*obj).state.get() };
    let in_flags = unsafe { (*in_prop).u32_buffer_flags };
    let frames = unsafe { (*in_prop).u32_valid_frame_count };

    unsafe {
        (*out_prop).u32_valid_frame_count = frames;
    }

    if in_flags != BUFFER_VALID || frames == 0 {
        unsafe {
            (*out_prop).u32_buffer_flags = if in_flags == BUFFER_SILENT { BUFFER_SILENT } else { BUFFER_INVALID };
        }
        if let (Some(shm), Some(slot)) = (state.shm.as_ref(), state.slot_idx) {
            let now_ms = unsafe { GetTickCount64() };
            shm.record_peaks(slot, now_ms, 0.0, 0.0);
        }
        return;
    }

    let in_ptr = unsafe { (*in_prop).p_buffer as *const f32 };
    let out_ptr = unsafe { (*out_prop).p_buffer as *mut f32 };
    let channels = state.channels as usize;
    let total_samples = (frames as usize).saturating_mul(channels);
    if in_ptr.is_null() || out_ptr.is_null() || total_samples == 0 || channels == 0 || channels > MAX_AUDIO_CHANNELS {
        unsafe { (*out_prop).u32_buffer_flags = BUFFER_INVALID };
        return;
    }

    if in_ptr != out_ptr as *const f32 {
        unsafe {
            ptr::copy_nonoverlapping(in_ptr, out_ptr, total_samples);
        }
    }

    let out_slice = unsafe { std::slice::from_raw_parts_mut(out_ptr, total_samples) };

    if let (Some(shm), Some(slot)) = (state.shm.as_ref(), state.slot_idx) {
        let now_ms = unsafe { GetTickCount64() };
        if shm.is_active(now_ms) {
            let assigned = shm.assigned_channel(slot);
            if (assigned as usize) < CHANNEL_COUNT {
                let seq = shm.channel_seq(assigned as usize);
                if assigned != state.last_channel || seq != state.last_seq {
                    if let Some(cfg) = shm.read_channel(assigned as usize) {
                        state
                            .processor
                            .apply_config(cfg.active, cfg.preamp_db, &cfg.bands[..cfg.band_count]);
                        state.last_channel = assigned;
                        state.last_seq = cfg.seq;
                    }
                }
            } else {
                state.processor.set_bypass();
                state.last_channel = UNASSIGNED_CHANNEL;
                state.last_seq = u32::MAX;
            }
        } else {
            state.processor.set_bypass();
            state.last_channel = UNASSIGNED_CHANNEL;
            state.last_seq = u32::MAX;
        }

        let (pre_peak, post_peak) = state.processor.process_interleaved(out_slice, channels);
        shm.record_peaks(slot, now_ms, pre_peak, post_peak);
    }

    unsafe {
        (*out_prop).u32_buffer_flags = BUFFER_VALID;
    }
}

unsafe extern "system" fn rt_calc_frames(_this: *mut c_void, frames: u32) -> u32 {
    frames
}

unsafe extern "system" fn sysfx2_get_effects_list(
    _this: *mut c_void,
    pp_effects_ids: *mut *mut Guid,
    pc_effects: *mut u32,
    _event: *mut c_void,
) -> i32 {
    if pp_effects_ids.is_null() || pc_effects.is_null() {
        return E_POINTER;
    }
    unsafe {
        *pp_effects_ids = ptr::null_mut();
        *pc_effects = 0;
    }
    S_OK
}

#[repr(C)]
struct EqClassFactory {
    lp_vtbl: *const IClassFactoryVtbl,
}

unsafe impl Sync for EqClassFactory {}

const FACTORY_VTBL: IClassFactoryVtbl = IClassFactoryVtbl {
    query_interface: cf_qi,
    add_ref: cf_add_ref,
    release: cf_release,
    create_instance: cf_create_instance,
    lock_server: cf_lock_server,
};

static CLASS_FACTORY: EqClassFactory = EqClassFactory {
    lp_vtbl: &FACTORY_VTBL,
};

unsafe extern "system" fn cf_qi(this: *mut c_void, riid: *const Guid, ppv: *mut *mut c_void) -> i32 {
    if ppv.is_null() {
        return E_POINTER;
    }
    unsafe { *ppv = ptr::null_mut() };
    if riid.is_null() {
        return E_INVALIDARG;
    }
    let iid = unsafe { *riid };
    if iid == IID_IUNKNOWN || iid == IID_ICLASS_FACTORY {
        unsafe { *ppv = this };
        S_OK
    } else {
        E_NOINTERFACE
    }
}

unsafe extern "system" fn cf_add_ref(_this: *mut c_void) -> u32 {
    2
}

unsafe extern "system" fn cf_release(_this: *mut c_void) -> u32 {
    1
}

unsafe extern "system" fn cf_create_instance(
    _this: *mut c_void,
    p_unk_outer: *mut c_void,
    riid: *const Guid,
    ppv: *mut *mut c_void,
) -> i32 {
    if ppv.is_null() {
        return E_POINTER;
    }
    unsafe { *ppv = ptr::null_mut() };
    if !p_unk_outer.is_null() {
        return CLASS_E_NOAGGREGATION;
    }
    if riid.is_null() {
        return E_INVALIDARG;
    }

    let obj = Box::into_raw(Box::new(EqApoObject {
        vtbl_apo: &APO_VTBL,
        vtbl_rt: &RT_VTBL,
        vtbl_cfg: &CFG_VTBL,
        vtbl_sysfx: &SYSFX_VTBL,
        vtbl_sysfx2: &SYSFX2_VTBL,
        ref_count: AtomicU32::new(1),
        state: UnsafeCell::new(ApoState::new()),
    }));
    ACTIVE_OBJECTS.fetch_add(1, Ordering::AcqRel);

    let hr = unsafe { query_interface_obj(obj, riid, ppv) };
    unsafe { release_obj(obj) };
    hr
}

unsafe extern "system" fn cf_lock_server(_this: *mut c_void, f_lock: i32) -> i32 {
    if f_lock != 0 {
        SERVER_LOCKS.fetch_add(1, Ordering::AcqRel);
    } else {
        SERVER_LOCKS.fetch_sub(1, Ordering::AcqRel);
    }
    S_OK
}

#[unsafe(no_mangle)]
pub unsafe extern "system" fn DllGetClassObject(
    rclsid: *const Guid,
    riid: *const Guid,
    ppv: *mut *mut c_void,
) -> i32 {
    if ppv.is_null() {
        return E_POINTER;
    }
    unsafe { *ppv = ptr::null_mut() };
    if rclsid.is_null() || riid.is_null() {
        return E_INVALIDARG;
    }
    if unsafe { *rclsid } != CLSID_PEWPEWBOOMBOOM_APO {
        return CLASS_E_CLASSNOTAVAILABLE;
    }
    let factory = &CLASS_FACTORY as *const EqClassFactory as *mut c_void;
    unsafe { cf_qi(factory, riid, ppv) }
}

#[unsafe(no_mangle)]
pub extern "system" fn DllCanUnloadNow() -> i32 {
    if ACTIVE_OBJECTS.load(Ordering::Acquire) == 0 && SERVER_LOCKS.load(Ordering::Acquire) == 0 {
        S_OK
    } else {
        S_FALSE
    }
}
