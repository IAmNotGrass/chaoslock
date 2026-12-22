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
	build_pack(&manifest, &out);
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

// Embed the managed pack writer, never the player's original or generated VPK.
fn build_pack(manifest: &std::path::Path, out: &std::path::Path) {
	let tool = manifest.join("../tools/StreetBrawl");
	for file in ["Program.cs", "Settings.cs", "StreetBrawlPack.csproj"] {
		println!("cargo:rerun-if-changed={}", tool.join(file).display());
	}
	let dst = out.join("brawl-pack");
	let status = std::process::Command::new("dotnet")
		.arg("build").arg(tool).args(["-c", "Release", "-p:UseAppHost=false", "-o"]).arg(&dst)
		.status().expect(".NET 10 SDK is required to build the Street Brawl pack writer");
	assert!(status.success(), "Street Brawl pack writer build failed");
	let mut files = Vec::new();
	for entry in std::fs::read_dir(dst).unwrap() {
		let entry = entry.unwrap();
		let name = entry.file_name().into_string().unwrap();
		if name.ends_with(".dll") || name.ends_with(".json") {
			files.push(format!(r#"("{name}", include_bytes!("brawl-pack/{name}") as &[u8])"#));
		}
	}
	files.sort();
	std::fs::write(out.join("pack_files.rs"), format!("&[{}]", files.join(",\n"))).unwrap();
}
