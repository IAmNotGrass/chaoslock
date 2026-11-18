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
}
