use std::collections::VecDeque;
use std::sync::atomic::{AtomicBool, AtomicI64, AtomicU32, Ordering};
use std::sync::mpsc::{Receiver, SyncSender, TrySendError, sync_channel};
use std::sync::{Arc, Mutex, MutexGuard, OnceLock};

use media_decode::Nv12Frame;

pub const AHEAD_MIN_PIXELS: usize = 1280 * 720;
pub const AHEAD_LATE_MAX_US: i64 = 40_000;
pub const AHEAD_KEEP: usize = crate::pool::POOL_SLOTS + 1;
const QUEUE: usize = 2;
const SPARE_NV12: usize = QUEUE + 1;
const SPARE_BGRA: usize = 2;
pub const BACKOFF_FRAMES: u32 = 60;
pub const BACKOFF_MISSES: u32 = 4;

pub type Converter = fn(&Nv12Frame, &mut Vec<u8>) -> bool;

static CONVERTER: OnceLock<Converter> = OnceLock::new();

pub fn set_converter(converter: Converter) {
    let _ = CONVERTER.set(converter);
}

pub fn converter() -> Option<Converter> {
    CONVERTER.get().copied()
}

pub struct Converted {
    pub pts_us: i64,
    pub width: u32,
    pub height: u32,
    pub bgra: Vec<u8>,
}

#[derive(Default)]
struct Kept {
    frames: VecDeque<Converted>,
    spare_nv12: Vec<Vec<u8>>,
    spare_bgra: Vec<Vec<u8>>,
}

impl Kept {
    fn spare_bgra(&mut self, bgra: Vec<u8>) {
        if self.spare_bgra.len() < SPARE_BGRA {
            self.spare_bgra.push(bgra);
        }
    }

    fn spare_nv12(&mut self, nv12: Vec<u8>) {
        if self.spare_nv12.len() < SPARE_NV12 {
            self.spare_nv12.push(nv12);
        }
    }

    fn put(&mut self, frame: Converted) {
        while self.frames.len() >= AHEAD_KEEP {
            if let Some(old) = self.frames.pop_front() {
                self.spare_bgra(old.bgra);
            }
        }
        self.frames.push_back(frame);
    }
}

type Shared = Arc<Mutex<Kept>>;

fn lock(kept: &Shared) -> MutexGuard<'_, Kept> {
    kept.lock().unwrap_or_else(|e| e.into_inner())
}

#[derive(Default)]
pub struct BgraAhead {
    kept: Shared,
    queue: Mutex<Option<SyncSender<Nv12Frame>>>,
    pub noted: AtomicBool,
    submitted_pts: AtomicI64,
    backoff: AtomicU32,
    misses: AtomicU32,
}

fn convert_loop(kept: Shared, rx: Receiver<Nv12Frame>, convert: Converter) {
    while let Ok(frame) = rx.recv() {
        let mut out = lock(&kept).spare_bgra.pop().unwrap_or_default();
        let converted = convert(&frame, &mut out);
        let mut kept = lock(&kept);
        if converted {
            kept.put(Converted {
                pts_us: frame.pts_us,
                width: frame.width,
                height: frame.height,
                bgra: out,
            });
        } else {
            kept.spare_bgra(out);
        }
        kept.spare_nv12(frame.data);
    }
}

impl BgraAhead {
    pub fn put(&self, frame: Converted) {
        lock(&self.kept).put(frame);
    }

    pub fn nv12_buffer(&self) -> Vec<u8> {
        let mut buffer = lock(&self.kept).spare_nv12.pop().unwrap_or_default();
        buffer.clear();
        buffer
    }

    pub fn submit(&self, frame: Nv12Frame) -> bool {
        let Some(convert) = converter() else {
            lock(&self.kept).spare_nv12(frame.data);
            return false;
        };
        let mut queue = self.queue.lock().unwrap_or_else(|e| e.into_inner());
        if queue.is_none() {
            let (tx, rx) = sync_channel::<Nv12Frame>(QUEUE);
            let kept = Arc::clone(&self.kept);
            let spawned = std::thread::Builder::new()
                .name("bm-bgra-ahead".into())
                .spawn(move || convert_loop(kept, rx, convert));
            if spawned.is_err() {
                lock(&self.kept).spare_nv12(frame.data);
                return false;
            }
            *queue = Some(tx);
        }
        let pts_us = frame.pts_us;
        match queue.as_ref().expect("queue made").try_send(frame) {
            Ok(()) => {
                self.submitted_pts.store(pts_us, Ordering::Relaxed);
                true
            }
            Err(TrySendError::Full(frame)) | Err(TrySendError::Disconnected(frame)) => {
                lock(&self.kept).spare_nv12(frame.data);
                false
            }
        }
    }

    pub fn take(&self, pts_us: i64) -> Option<Converted> {
        let mut kept = lock(&self.kept);
        let at = kept.frames.iter().position(|f| f.pts_us == pts_us)?;
        for _ in 0..at {
            if let Some(old) = kept.frames.pop_front() {
                kept.spare_bgra(old.bgra);
            }
        }
        kept.frames.pop_front()
    }

    pub fn backing_off(&self) -> bool {
        let left = self.backoff.load(Ordering::Relaxed);
        if left == 0 {
            return false;
        }
        self.backoff.store(left - 1, Ordering::Relaxed);
        true
    }

    pub fn missed(&self, pts_us: i64) {
        if self.submitted_pts.load(Ordering::Relaxed) < pts_us || self.backoff.load(Ordering::Relaxed) != 0 {
            return;
        }
        let misses = self.misses.load(Ordering::Relaxed) + 1;
        if misses >= BACKOFF_MISSES {
            self.misses.store(0, Ordering::Relaxed);
            self.backoff.store(BACKOFF_FRAMES, Ordering::Relaxed);
        } else {
            self.misses.store(misses, Ordering::Relaxed);
        }
    }

    pub fn hit(&self) {
        self.misses.store(0, Ordering::Relaxed);
    }

    pub fn recycle(&self, bgra: Vec<u8>) {
        lock(&self.kept).spare_bgra(bgra);
    }

    pub fn len(&self) -> usize {
        lock(&self.kept).frames.len()
    }

    pub fn is_empty(&self) -> bool {
        self.len() == 0
    }

    pub fn spares(&self) -> (usize, usize) {
        let kept = lock(&self.kept);
        (kept.spare_nv12.len(), kept.spare_bgra.len())
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn converted(pts_us: i64) -> Converted {
        Converted {
            pts_us,
            width: 2,
            height: 2,
            bgra: vec![pts_us as u8; 16],
        }
    }

    #[test]
    fn a_take_finds_its_frame_and_drops_the_older_ones() {
        let ahead = BgraAhead::default();
        for pts in [0, 33, 66] {
            ahead.put(converted(pts));
        }
        assert!(ahead.take(50).is_none());
        assert_eq!(ahead.len(), 3);
        let got = ahead.take(33).expect("converted ahead");
        assert_eq!((got.pts_us, got.bgra[0]), (33, 33));
        assert_eq!(ahead.len(), 1);
        assert!(ahead.take(0).is_none());
        assert!(ahead.take(66).is_some());
        assert!(ahead.is_empty());
    }

    #[test]
    fn it_keeps_at_most_the_pools_frames() {
        let ahead = BgraAhead::default();
        for pts in 0..(AHEAD_KEEP as i64 + 3) {
            ahead.put(converted(pts));
        }
        assert_eq!(ahead.len(), AHEAD_KEEP);
        assert!(ahead.take(0).is_none());
        assert!(ahead.take(AHEAD_KEEP as i64 + 2).is_some());
    }

    #[test]
    fn dropped_and_taken_frames_give_their_buffers_back() {
        let ahead = BgraAhead::default();
        for pts in 0..(AHEAD_KEEP as i64 + 1) {
            ahead.put(converted(pts));
        }
        assert_eq!(ahead.spares(), (0, 1));
        let got = ahead.take(AHEAD_KEEP as i64).expect("the newest");
        assert_eq!(ahead.spares().1, SPARE_BGRA);
        ahead.recycle(got.bgra);
        assert_eq!(ahead.spares().1, SPARE_BGRA);
        assert!(ahead.nv12_buffer().is_empty());
    }

    fn fake(frame: &Nv12Frame, out: &mut Vec<u8>) -> bool {
        out.clear();
        out.resize((frame.width * frame.height * 4) as usize, frame.data[0]);
        true
    }

    fn nv12(ahead: &BgraAhead, pts_us: i64, fill: u8) -> Nv12Frame {
        let mut data = ahead.nv12_buffer();
        data.resize(12, fill);
        Nv12Frame {
            width: 4,
            height: 2,
            pts_us,
            color: Default::default(),
            data,
        }
    }

    fn wait_for(ahead: &BgraAhead, frames: usize) {
        let deadline = std::time::Instant::now() + std::time::Duration::from_secs(5);
        while ahead.len() < frames && std::time::Instant::now() < deadline {
            std::thread::sleep(std::time::Duration::from_millis(2));
        }
    }

    #[test]
    fn a_miss_on_a_handed_over_frame_backs_off() {
        set_converter(fake);
        let ahead = BgraAhead::default();
        ahead.missed(10);
        assert!(!ahead.backing_off());
        assert!(ahead.submit(nv12(&ahead, 10, 1)));
        for _ in 0..BACKOFF_MISSES - 1 {
            ahead.missed(5);
        }
        ahead.hit();
        ahead.missed(5);
        assert!(!ahead.backing_off());
        for _ in 0..BACKOFF_MISSES - 1 {
            ahead.missed(5);
        }
        for _ in 0..BACKOFF_FRAMES {
            assert!(ahead.backing_off());
        }
        assert!(!ahead.backing_off());
        ahead.missed(11);
        assert!(!ahead.backing_off());
    }

    #[test]
    fn the_converter_thread_converts_what_it_is_handed() {
        set_converter(fake);
        let ahead = BgraAhead::default();
        assert!(ahead.submit(nv12(&ahead, 7, 9)));
        wait_for(&ahead, 1);
        let got = ahead.take(7).expect("converted on the converter thread");
        assert_eq!((got.width, got.height, got.bgra.len(), got.bgra[0]), (4, 2, 32, 9));
    }

    #[test]
    fn a_running_session_reuses_its_buffers() {
        set_converter(fake);
        let ahead = BgraAhead::default();
        assert!(ahead.submit(nv12(&ahead, 1, 1)));
        wait_for(&ahead, 1);
        let first = ahead.take(1).expect("converted");
        let bgra = first.bgra.as_ptr() as usize;
        ahead.recycle(first.bgra);
        let deadline = std::time::Instant::now() + std::time::Duration::from_secs(5);
        while ahead.spares() != (1, 1) && std::time::Instant::now() < deadline {
            std::thread::sleep(std::time::Duration::from_millis(2));
        }
        assert_eq!(ahead.spares(), (1, 1));
        let copy = nv12(&ahead, 2, 2);
        assert_eq!(ahead.spares().0, 0);
        assert!(ahead.submit(copy));
        wait_for(&ahead, 1);
        let second = ahead.take(2).expect("converted");
        assert_eq!(second.bgra.as_ptr() as usize, bgra);
        assert_eq!(second.bgra[0], 2);
    }
}
