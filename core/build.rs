//! The plugin ships inside the binary, like it does in Chaoslock.exe.
//! PLUGIN_DLL: path to a built Chaoslock.dll (CI passes the one it just built); defaults to the
//! plugin project's Release output.

use std::path::PathBuf;

fn main() {
	let manifest = PathBuf::from(std::env::var("CARGO_MANIFEST_DIR").unwrap());
	let dll = std::env::var("PLUGIN_DLL")
		.map(PathBuf::from)
		.unwrap_or_else(|_| manifest.join("../Chaoslock/bin/Release/net10.0/Chaoslock.dll"));
	if !dll.is_file() {
		panic!("Chaoslock.dll not found at {}: build the plugin first, or set PLUGIN_DLL", dll.display());
	}
	let out = PathBuf::from(std::env::var("OUT_DIR").unwrap());
	std::fs::copy(&dll, out.join("Chaoslock.dll")).unwrap();
	println!("cargo:rerun-if-env-changed=PLUGIN_DLL");
	println!("cargo:rerun-if-changed={}", dll.display());
	println!("cargo:rerun-if-changed=../configs/Chaoslock/Chaoslock.jsonc");
	println!("cargo:rerun-if-changed=../ChaoslockServer/ui");

	// The Windows app's icon and name in Explorer and the taskbar. Needs Windows' resource
	// compiler, so only when building on Windows (a check from elsewhere skips it).
	let windows_app = std::env::var("CARGO_CFG_TARGET_OS").as_deref() == Ok("windows") && std::env::var("CARGO_FEATURE_DESKTOP").is_ok();
	if windows_app && std::env::var("HOST").is_ok_and(|h| h.contains("windows")) {
		let mut res = winresource::WindowsResource::new();
		res.set_icon("../ChaoslockServer/app.ico");
		res.set("ProductName", "Chaoslock");
		res.set("FileDescription", "Chaoslock");
		res.set("OriginalFilename", "Chaoslock.exe");
		res.compile().expect("Windows resources");
	}
}
