//! Windows-only pieces: the registry, the kill-on-close job, typing into the server's console,
//! and opening files and links.

use std::ffi::{OsStr, c_void};
use std::os::windows::ffi::{OsStrExt, OsStringExt};
use std::path::{Path, PathBuf};
use std::sync::{Mutex, OnceLock};
use windows_sys::Win32::Foundation::*;
use windows_sys::Win32::Storage::FileSystem::*;
use windows_sys::Win32::System::Console::*;
use windows_sys::Win32::System::Diagnostics::ToolHelp::*;
use windows_sys::Win32::System::JobObjects::*;
use windows_sys::Win32::System::Registry::*;
use windows_sys::Win32::System::Threading::*;
use windows_sys::Win32::UI::Shell::ShellExecuteW;
use windows_sys::Win32::UI::WindowsAndMessaging::*;

/// For the server: a console of its own that never shows.
pub const CREATE_NO_WINDOW: u32 = 0x0800_0000;

fn wide(s: impl AsRef<OsStr>) -> Vec<u16> {
	s.as_ref().encode_wide().chain(Some(0)).collect()
}

pub fn registry_string(current_user: bool, key: &str, value: &str) -> Option<String> {
	let root = if current_user { HKEY_CURRENT_USER } else { HKEY_LOCAL_MACHINE };
	let (key, value) = (wide(key), wide(value));
	let mut buf = vec![0u16; 1024];
	let mut size = (buf.len() * 2) as u32;
	let r = unsafe { RegGetValueW(root, key.as_ptr(), value.as_ptr(), RRF_RT_REG_SZ, std::ptr::null_mut(), buf.as_mut_ptr() as *mut c_void, &mut size) };
	if r != ERROR_SUCCESS {
		return None;
	}
	let len = (size as usize / 2).saturating_sub(1);
	Some(String::from_utf16_lossy(&buf[..len]))
}

// ── The server's lifetime ─────────────────────────────────────────

struct Job(HANDLE);
unsafe impl Send for Job {}
unsafe impl Sync for Job {}

/// A kill-on-close job: a server put in it dies when this program exits, even if it crashes, so a
/// hidden server never outlives its window and keeps holding the port. Never closed on purpose.
fn job() -> HANDLE {
	static JOB: OnceLock<Job> = OnceLock::new();
	JOB.get_or_init(|| unsafe {
		let job = CreateJobObjectW(std::ptr::null(), std::ptr::null());
		let mut info: JOBOBJECT_EXTENDED_LIMIT_INFORMATION = std::mem::zeroed();
		info.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
		SetInformationJobObject(job, JobObjectExtendedLimitInformation, &info as *const _ as *const c_void, std::mem::size_of_val(&info) as u32);
		Job(job)
	})
	.0
}

pub fn bind_to_this_program(process: *mut c_void) -> bool {
	unsafe { AssignProcessToJobObject(job(), process as HANDLE) != 0 }
}

fn image_path(h: HANDLE) -> Option<PathBuf> {
	let mut buf = vec![0u16; 32768];
	let mut len = buf.len() as u32;
	(unsafe { QueryFullProcessImageNameW(h, PROCESS_NAME_WIN32, buf.as_mut_ptr(), &mut len) } != 0)
		.then(|| PathBuf::from(std::ffi::OsString::from_wide(&buf[..len as usize])))
}

/// Ends every deadworks.exe running from inside `dir` (a crashed server can take a few seconds to
/// die, and keeps its port meanwhile). Anyone else's servers are left alone.
pub fn kill_servers_in(dir: &Path) -> usize {
	let dir = dir.to_string_lossy().to_lowercase();
	let mut killed = 0;
	unsafe {
		let snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
		if snap == INVALID_HANDLE_VALUE {
			return 0;
		}
		let mut e: PROCESSENTRY32W = std::mem::zeroed();
		e.dwSize = std::mem::size_of::<PROCESSENTRY32W>() as u32;
		let mut ok = Process32FirstW(snap, &mut e) != 0;
		while ok {
			let name = String::from_utf16_lossy(&e.szExeFile[..e.szExeFile.iter().position(|&c| c == 0).unwrap_or(0)]);
			if name.eq_ignore_ascii_case("deadworks.exe") {
				let h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_TERMINATE | PROCESS_SYNCHRONIZE, 0, e.th32ProcessID);
				if !h.is_null() {
					if image_path(h).is_some_and(|p| p.to_string_lossy().to_lowercase().starts_with(&dir)) {
						crate::log::warn(format!("结束上次残留的服务器进程（PID {}）", e.th32ProcessID));
						TerminateProcess(h, 1);
						WaitForSingleObject(h, 10_000);
						killed += 1;
					}
					CloseHandle(h);
				}
			}
			ok = Process32NextW(snap, &mut e) != 0;
		}
		CloseHandle(snap);
	}
	killed
}

pub fn kill_pid(pid: u32) {
	unsafe {
		let h = OpenProcess(PROCESS_TERMINATE, 0, pid);
		if !h.is_null() {
			TerminateProcess(h, 1);
			CloseHandle(h);
		}
	}
}

// ── Commands ──────────────────────────────────────────────────────

/// Types a command into the server's hidden console, the way the official Deadworks launcher does
/// on Windows: attach to the server's console, write key events to CONIN$, detach. The server
/// echoes the command to its output. (The Windows server takes no input from a pipe and opens
/// no RCON listener, so this is the one input path that works.)
pub fn console_send_line(pid: u32, line: &str) -> Result<(), String> {
	static GATE: Mutex<()> = Mutex::new(());
	let mut records = vec![];
	for ch in format!("{line}\r").encode_utf16() {
		for down in [1, 0] {
			let mut r: INPUT_RECORD = unsafe { std::mem::zeroed() };
			r.EventType = KEY_EVENT as u16;
			r.Event.KeyEvent.bKeyDown = down;
			r.Event.KeyEvent.wRepeatCount = 1;
			r.Event.KeyEvent.wVirtualKeyCode = if ch == 13 { 0x0D } else { 0 };
			r.Event.KeyEvent.uChar.UnicodeChar = ch;
			records.push(r);
		}
	}
	// A process can be attached to one console at a time.
	let _g = GATE.lock().unwrap();
	unsafe {
		FreeConsole();
		let r = (|| {
			if AttachConsole(pid) == 0 {
				return Err(format!("连接不到服务器控制台（错误 {}）", GetLastError()));
			}
			let conin = wide("CONIN$");
			let h = CreateFileW(conin.as_ptr(), GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, std::ptr::null(), OPEN_EXISTING, 0, std::ptr::null_mut());
			if h == INVALID_HANDLE_VALUE {
				return Err(format!("打不开服务器控制台（错误 {}）", GetLastError()));
			}
			let mut written = 0;
			let ok = WriteConsoleInputW(h, records.as_ptr(), records.len() as u32, &mut written);
			CloseHandle(h);
			if ok == 0 { Err(format!("无法向服务器控制台输入（错误 {}）", GetLastError())) } else { Ok(()) }
		})();
		FreeConsole();
		reset_std_handles();
		r
	}
}

/// Attaching to a console points this process's standard handles at it, and FreeConsole leaves
/// them dangling. The next server would inherit that dead handle as its stdin, and a server whose
/// stdin isn't null spams "GetLine: !GetNumberOfConsoleInputEvents" and ignores every command.
/// Null is what a window app starts with, and what a server must get.
pub fn reset_std_handles() {
	unsafe {
		SetStdHandle(STD_INPUT_HANDLE, std::ptr::null_mut());
		SetStdHandle(STD_OUTPUT_HANDLE, std::ptr::null_mut());
		SetStdHandle(STD_ERROR_HANDLE, std::ptr::null_mut());
	}
}

// ── The desktop ───────────────────────────────────────────────────

/// Open folders in Explorer and the plugin configuration in the user's associated editor.
pub fn reveal(path: &Path) {
	let (verb, file) = (wide("open"), wide(path));
	let status = unsafe {
		ShellExecuteW(std::ptr::null_mut(), verb.as_ptr(), file.as_ptr(), std::ptr::null(), std::ptr::null(), SW_SHOWNORMAL)
	};
	if status as isize <= 32 && path.is_file() {
		let _ = std::process::Command::new("explorer.exe").arg(format!("/select,{}", path.display())).spawn();
	}
}

/// In the default browser; only web links.
pub fn open_url(url: &str) {
	if !(url.starts_with("https://") || url.starts_with("http://")) {
		return;
	}
	let (verb, url) = (wide("open"), wide(url));
	unsafe { ShellExecuteW(std::ptr::null_mut(), verb.as_ptr(), url.as_ptr(), std::ptr::null(), std::ptr::null(), SW_SHOWNORMAL) };
}

/// A message box with OK and Cancel; true for OK.
pub fn ask(text: &str) -> bool {
	let (text, caption) = (wide(text), wide("Chaoslock"));
	unsafe { MessageBoxW(std::ptr::null_mut(), text.as_ptr(), caption.as_ptr(), MB_OKCANCEL | MB_ICONWARNING) == IDOK }
}

/// The user's Downloads folder (where a saved log goes).
pub fn downloads() -> PathBuf {
	std::env::var_os("USERPROFILE").map(|p| PathBuf::from(p).join("Downloads")).filter(|p| p.is_dir()).unwrap_or_else(std::env::temp_dir)
}

/// Windows 11 draws the title bar in the app's own dark brown (as the C# app did); older
/// Windows keeps tao's dark title bar.
pub fn dark_caption(hwnd: isize) {
	use windows_sys::Win32::Graphics::Dwm::DwmSetWindowAttribute;
	const DWMWA_CAPTION_COLOR: u32 = 35;
	let colour: u32 = 0x0009_0C0E; // COLORREF 0x00BBGGRR: rgb(14, 12, 9)
	unsafe { DwmSetWindowAttribute(hwnd as HWND, DWMWA_CAPTION_COLOR as _, &colour as *const u32 as *const c_void, 4) };
}

/// A folder picker; None when cancelled.
pub fn pick_folder(title: &str) -> Option<PathBuf> {
	use windows_sys::Win32::System::Com::{COINIT_APARTMENTTHREADED, CoInitializeEx, CoTaskMemFree};
	use windows_sys::Win32::UI::Shell::{BIF_NEWDIALOGSTYLE, BIF_RETURNONLYFSDIRS, BROWSEINFOW, SHBrowseForFolderW, SHGetPathFromIDListW};
	let title = wide(title);
	unsafe {
		CoInitializeEx(std::ptr::null(), COINIT_APARTMENTTHREADED as _);
		let mut info: BROWSEINFOW = std::mem::zeroed();
		info.hwndOwner = GetForegroundWindow();
		info.lpszTitle = title.as_ptr();
		info.ulFlags = BIF_RETURNONLYFSDIRS | BIF_NEWDIALOGSTYLE;
		let pidl = SHBrowseForFolderW(&info);
		if pidl.is_null() {
			return None;
		}
		let mut buf = vec![0u16; 32768];
		let ok = SHGetPathFromIDListW(pidl, buf.as_mut_ptr()) != 0;
		CoTaskMemFree(pidl as *const c_void);
		let len = buf.iter().position(|&c| c == 0).unwrap_or(0);
		ok.then(|| PathBuf::from(std::ffi::OsString::from_wide(&buf[..len])))
	}
}

/// A "save as" dialog for a log file; None when cancelled.
pub fn save_log_as(default_name: &str) -> Option<PathBuf> {
	use windows_sys::Win32::UI::Controls::Dialogs::{GetSaveFileNameW, OFN_OVERWRITEPROMPT, OFN_PATHMUSTEXIST, OPENFILENAMEW};
	let mut file: Vec<u16> = default_name.encode_utf16().collect();
	file.resize(32768, 0);
	let filter: Vec<u16> = "日志 (*.log)\0*.log\0所有文件\0*.*\0\0".encode_utf16().collect();
	let (ext, dir) = (wide("log"), wide(downloads()));
	unsafe {
		let mut ofn: OPENFILENAMEW = std::mem::zeroed();
		ofn.lStructSize = std::mem::size_of::<OPENFILENAMEW>() as u32;
		ofn.hwndOwner = GetForegroundWindow();
		ofn.lpstrFilter = filter.as_ptr();
		ofn.lpstrFile = file.as_mut_ptr();
		ofn.nMaxFile = file.len() as u32;
		ofn.lpstrDefExt = ext.as_ptr();
		ofn.lpstrInitialDir = dir.as_ptr();
		ofn.Flags = OFN_OVERWRITEPROMPT | OFN_PATHMUSTEXIST;
		if GetSaveFileNameW(&mut ofn) == 0 {
			return None;
		}
	}
	let len = file.iter().position(|&c| c == 0).unwrap_or(0);
	Some(PathBuf::from(std::ffi::OsString::from_wide(&file[..len])))
}
