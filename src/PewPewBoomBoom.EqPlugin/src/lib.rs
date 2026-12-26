//! The equalizer that runs inside Windows' audio engine. The engine creates one of these for every stream that an app
//! plays to an output, and it changes that stream's tone in place, without delay. The curves come from the app.
//!
//! A fault or a wait in here stops all sound on the PC, so this does as little as it can and checks what it is given.
#![deny(unsafe_op_in_unsafe_fn)]
// On other systems only the tests run, without the parts that need Windows.
#![cfg_attr(not(windows), allow(dead_code))]

#[cfg(windows)]
mod effect;
mod filter;
mod link;
#[cfg(windows)]
mod shared;
mod sound;
#[cfg(windows)]
mod windows;

#[cfg(windows)]
mod entry {
    use crate::effect;
    use crate::windows::*;
    use std::ptr::{from_ref, null_mut};

    #[repr(C)]
    struct Factory(&'static ClassFactory);

    static METHODS: ClassFactory = ClassFactory { unknown: Unknown { query, add_ref: forever, release: forever }, create, lock_server };
    static FACTORY: Factory = Factory(&METHODS);

    unsafe extern "system" fn query(this: Pointer, interface: *const Guid, out: *mut Pointer) -> Status {
        unsafe {
            let known = matches!(*interface, IID_UNKNOWN | IID_CLASS_FACTORY);
            *out = if known { this } else { null_mut() };
            if known { S_OK } else { E_NOINTERFACE }
        }
    }

    /// The factory is never created or destroyed, so nobody has to count.
    unsafe extern "system" fn forever(_: Pointer) -> u32 {
        1
    }

    unsafe extern "system" fn create(_: Pointer, outer: Pointer, interface: *const Guid, out: *mut Pointer) -> Status {
        unsafe { effect::create(outer, interface, out) }
    }

    unsafe extern "system" fn lock_server(_: Pointer, _: i32) -> Status {
        S_OK
    }

    /// # Safety
    /// Called by COM.
    #[unsafe(no_mangle)]
    unsafe extern "system" fn DllGetClassObject(class: *const Guid, interface: *const Guid, out: *mut Pointer) -> Status {
        unsafe {
            *out = null_mut();
            if *class != effect::CLASS {
                return CLASS_E_CLASSNOTAVAILABLE;
            }
            query(from_ref(&FACTORY).cast_mut().cast(), interface, out)
        }
    }

    /// Stays loaded for as long as the audio engine runs, because the shared memory does too.
    #[unsafe(no_mangle)]
    extern "system" fn DllCanUnloadNow() -> Status {
        S_FALSE
    }

    #[cfg(test)]
    mod tests {
        use super::*;

        #[test]
        fn windows_gets_an_effect_from_the_factory() {
            unsafe {
                let mut factory = null_mut();
                assert_eq!(DllGetClassObject(&IID_APO, &IID_CLASS_FACTORY, &mut factory), CLASS_E_CLASSNOTAVAILABLE);
                assert_eq!(DllGetClassObject(&effect::CLASS, &IID_APO, &mut factory), E_NOINTERFACE);
                assert_eq!(DllGetClassObject(&effect::CLASS, &IID_CLASS_FACTORY, &mut factory), S_OK);
                let mut apo = null_mut();
                let methods = &**factory.cast::<*const ClassFactory>();
                assert_eq!((methods.create)(factory, null_mut(), &IID_APO, &mut apo), S_OK);
                assert_eq!((unknown(apo).release)(apo), 0);
            }
        }
    }
}
