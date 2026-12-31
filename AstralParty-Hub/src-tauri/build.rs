fn main() {
    #[cfg(feature = "web-ui")]
    {
        // Embed our own updater; never run a helper discovered through PATH or a downloaded script.
        use sha2::{Digest, Sha256};
        use std::{fs, path::PathBuf, process::Command};

        let manifest_dir = PathBuf::from(std::env::var_os("CARGO_MANIFEST_DIR").unwrap());
        let root = manifest_dir.join("../../tools");
        println!("cargo:rerun-if-changed={}", root.join("HubUpdater.cs").display());
        println!("cargo:rerun-if-changed={}", root.join("update-public-cert.txt").display());
        let compiler = PathBuf::from(std::env::var_os("WINDIR").expect("Windows build required"))
            .join("Microsoft.NET/Framework64/v4.0.30319/csc.exe");
        let output_dir = PathBuf::from(std::env::var_os("OUT_DIR").unwrap());
        let output = output_dir.join("XingShuUpdate.exe");
        let status = Command::new(&compiler).args(["/nologo", "/target:exe", "/optimize+", "/codepage:65001",
            "/reference:System.Web.Extensions.dll", "/reference:System.Windows.Forms.dll", "/reference:System.Security.dll",
            "/reference:System.IO.Compression.dll", "/reference:System.IO.Compression.FileSystem.dll"])
            .arg(format!("/resource:{},update-cert", root.join("update-public-cert.txt").display()))
            .arg(format!("/out:{}", output.display())).arg(root.join("HubUpdater.cs"))
            .status().expect("Cannot compile bundled updater");
        assert!(status.success(), "Bundled updater did not compile");

        let component_manifest = manifest_dir.join("src/launcher_component_release.json");
        let component_source = root.join("GroupTestInstaller.cs");
        println!("cargo:rerun-if-changed={}", component_manifest.display());
        println!("cargo:rerun-if-changed={}", component_source.display());
        let digest = Sha256::digest(fs::read(&component_manifest).expect("Read desktop component manifest"));
        let identity = output_dir.join("ComponentPackageIdentity.cs");
        fs::write(&identity, format!(
            "internal static class PackageIdentity {{ internal const string ManifestSha256 = \"{digest:x}\"; }}"
        )).expect("Write desktop component manifest identity");
        let status = Command::new(&compiler)
            .args(["/nologo", "/codepage:65001", "/target:winexe", "/optimize+", "/platform:anycpu", "/nowarn:0649",
                "/reference:System.Windows.Forms.dll", "/reference:System.Drawing.dll", "/reference:System.Web.Extensions.dll"])
            .arg(format!("/out:{}", output_dir.join("XingShuComponentInstaller.exe").display()))
            .arg(component_source)
            .arg(identity)
            .status().expect("Cannot compile bundled desktop component installer");
        assert!(status.success(), "Bundled desktop component installer did not compile");

        // The game-speed mod's system component. Built from our own source by the compiler that builds everything here.
        let clock = root.join("system_clock/version.rs");
        println!("cargo:rerun-if-changed={}", clock.display());
        let clock_dir = output_dir.join("system_clock");
        fs::create_dir_all(&clock_dir).expect("Create folder for the system component");
        let status = Command::new(std::env::var_os("RUSTC").expect("Cargo names its compiler"))
            .args(["--edition", "2024", "--crate-type", "cdylib", "--crate-name", "version",
                "-C", "opt-level=2", "-C", "target-feature=+crt-static", "-C", "strip=symbols", "--target"])
            .arg(std::env::var("TARGET").unwrap())
            .arg("--out-dir").arg(&clock_dir).arg(clock)
            .status().expect("Cannot compile bundled system component");
        assert!(status.success(), "Bundled system component did not compile");

        // Rewrites the published plugin for a newer game. Cecil travels inside it and is loaded from memory.
        let mut adapter = Command::new(compiler);
        adapter.args(["/nologo", "/codepage:65001", "/target:exe", "/optimize+", "/platform:anycpu", "/nowarn:0649",
            "/reference:System.Web.Extensions.dll", "/reference:netstandard.dll"]);
        // Identifies the adapter. The built file cannot: the compiler gives every build another content.
        let mut stamp = Sha256::new();
        for (name, expected) in [
            ("Mono.Cecil.dll", "2ef35493fd1b75b3704f7068fc7dd26623fc9ddd93c6cd578d9f8a11de4f12a5"),
            ("Mono.Cecil.Rocks.dll", "0487baf527521af48333e485a38940e8c36c3a37573fe5d36cba7140fe2c75dc"),
        ] {
            let library = root.join("vendor/mono-cecil").join(name);
            println!("cargo:rerun-if-changed={}", library.display());
            let digest = Sha256::digest(fs::read(&library).expect("Read bundled Mono.Cecil"));
            assert_eq!(format!("{digest:x}"), expected, "{name} is not the reviewed build");
            stamp.update(digest);
            adapter.arg(format!("/reference:{}", library.display())).arg(format!("/resource:{},{name}", library.display()));
        }
        adapter.arg(format!("/out:{}", output_dir.join("XingShuRuntimeAdapter.exe").display()));
        for name in ["RuntimeAdapter.cs", "RuntimeAdapterCompat.cs", "RuntimeAdapterEnums.cs", "RuntimeAdapterHooks.cs"] {
            let source = root.join(name);
            println!("cargo:rerun-if-changed={}", source.display());
            // Line endings depend on the checkout.
            let text: Vec<u8> = fs::read(&source).expect("Read runtime adapter source").into_iter().filter(|b| *b != b'\r').collect();
            stamp.update(name);
            stamp.update(Sha256::digest(text));
            adapter.arg(source);
        }
        println!("cargo:rustc-env=XINGSHU_ADAPTER_SOURCE={}", &format!("{:x}", stamp.finalize())[..16]);
        let status = adapter.status().expect("Cannot compile bundled runtime adapter");
        assert!(status.success(), "Bundled runtime adapter did not compile");
    }
    // Tauri tracks its config and capabilities, but Windows resources also
    // need rebuilding when the brand icon changes at the same file path.
    println!("cargo:rerun-if-changed=icons");
    #[cfg(target_os = "windows")]
    {
        println!(r#"cargo:rustc-link-arg=/manifestdependency:type='win32' name='Microsoft.Windows.Common-Controls' version='6.0.0.0' processorArchitecture='*' publicKeyToken='6595b64144ccf1df' language='*'"#);
    }
    #[cfg(feature = "web-ui")]
    tauri_build::build()
}
