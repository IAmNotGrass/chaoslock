//! The Windows app (Chaoslock.exe): the same program as the headless one, shown in a window of
//! its own instead of a browser. The panel listens on a random port on 127.0.0.1 only, and the
//! window gets in with a one-time ticket, so nothing else on the PC can use it. The window is
//! WebView2 through wry/tao (Tauri's window and webview libraries); it needs the WebView2
//! runtime, which Windows 11 has and Windows 10 gets with Edge.

#![cfg_attr(windows, windows_subsystem = "windows")]

#[cfg(not(windows))]
fn main() {
	eprintln!("The Chaoslock window is the Windows app; elsewhere run `chaoslock` (the panel in a browser).");
}

#[cfg(windows)]
fn main() {
	desktop::run();
}

#[cfg(windows)]
mod desktop {
	use chaoslock::app::{App, Close, Shell, ShellRequest};
	use chaoslock::auth::Auth;
	use chaoslock::{web, win};
	use std::net::SocketAddr;
	use std::sync::Arc;
	use tao::dpi::LogicalSize;
	use tao::event::{Event, WindowEvent};
	use tao::event_loop::{ControlFlow, EventLoopBuilder};
	use tao::window::{Icon, Theme, WindowBuilder};
	use wry::{NewWindowResponse, WebContext, WebViewBuilder, WebViewBuilderExtWindows};

	const WEBVIEW2_DOWNLOAD: &str = "https://developer.microsoft.com/microsoft-edge/webview2/";
	const BACKGROUND: (u8, u8, u8, u8) = (20, 17, 13, 255);

	enum UserEvent {
		Quit,
	}

	/// The window can't show without WebView2: says so and offers Microsoft's download page.
	fn explain_webview2(problem: &str) {
		let text = format!(
			"{problem}\n\nWindows 11 自带它，Windows 10 装了 Edge 一般也有。点「确定」打开微软的下载页，安装「Evergreen Bootstrapper」后重新打开 Chaoslock。"
		);
		if win::ask(&text) {
			win::open_url(WEBVIEW2_DOWNLOAD);
		}
	}

	fn icon() -> Option<Icon> {
		let png = png::Decoder::new(std::io::Cursor::new(&include_bytes!("../../ChaoslockServer/ui/emblem.png")[..]));
		let mut reader = png.read_info().ok()?;
		let mut buf = vec![0; reader.output_buffer_size()];
		let info = reader.next_frame(&mut buf).ok()?;
		if info.color_type != png::ColorType::Rgba {
			return None;
		}
		Icon::from_rgba(buf[..info.buffer_size()].to_vec(), info.width, info.height).ok()
	}

	pub fn run() {
		if wry::webview_version().is_err() {
			explain_webview2("这台电脑缺少界面组件 WebView2。");
			return;
		}
		chaoslock::log::quiet_stdout(); // no console here; and stdout is borrowed while typing into the server's
		let data = chaoslock::default_data_dir();
		let _ = std::fs::create_dir_all(&data);

		let event_loop = EventLoopBuilder::<UserEvent>::with_user_event().build();
		let proxy = event_loop.create_proxy();
		let shell: Shell = Arc::new(move |r| match r {
			ShellRequest::Quit => {
				let _ = proxy.send_event(UserEvent::Quit);
			}
		});

		// The program proper, on its own threads.
		let rt = tokio::runtime::Runtime::new().expect("runtime");
		let auth = Arc::new(Auth::tickets_only());
		let (app, addr) = rt.block_on(async {
			let app = App::new(data.clone(), Some(shell));
			let listener = tokio::net::TcpListener::bind("127.0.0.1:0").await.expect("listen");
			let addr = listener.local_addr().expect("address");
			let router = web::router(web::Web { app: app.clone(), auth: auth.clone() });
			tokio::spawn(async move {
				let _ = axum::serve(listener, router.into_make_service_with_connect_info::<SocketAddr>()).await;
			});
			(app, addr)
		});
		let origin = format!("http://{addr}/");
		let url = format!("{origin}auth?t={}", auth.issue_ticket());

		let window = match WindowBuilder::new()
			.with_title("Chaoslock")
			.with_inner_size(LogicalSize::new(1200.0, 800.0))
			.with_min_inner_size(LogicalSize::new(980.0, 640.0))
			.with_theme(Some(Theme::Dark))
			.with_window_icon(icon())
			.build(&event_loop)
		{
			Ok(w) => w,
			Err(e) => {
				win::ask(&format!("无法创建窗口：{e}"));
				return;
			}
		};

		{
			use tao::platform::windows::WindowExtWindows;
			win::dark_caption(window.hwnd());
		}

		let mut context = WebContext::new(Some(data.join("webview")));
		let nav_origin = origin.clone();
		let webview = WebViewBuilder::new_with_web_context(&mut context)
			.with_url(url)
			.with_background_color(BACKGROUND)
			.with_devtools(false)
			.with_hotkeys_zoom(false)
			.with_browser_accelerator_keys(false) // no F5 / Ctrl+R reloading the app away
			.with_default_context_menus(false)
			.with_theme(wry::Theme::Dark)
			// Links leave the app for the browser.
			.with_navigation_handler(move |u| {
				if u.starts_with(&nav_origin) {
					return true;
				}
				win::open_url(&u);
				false
			})
			.with_new_window_req_handler(|u, _| {
				win::open_url(&u);
				NewWindowResponse::Deny
			})
			.build(&window);
		let webview = match webview {
			Ok(w) => w,
			Err(e) => {
				explain_webview2(&format!("界面组件 WebView2 启动失败（{e}）。"));
				return;
			}
		};

		event_loop.run(move |event, _, flow| {
			*flow = ControlFlow::Wait;
			// Kept alive for as long as the window is.
			let _ = (&webview, &window, &context, &rt);
			match event {
				Event::WindowEvent { event: WindowEvent::CloseRequested, .. } => match app.request_close() {
					Close::Now => *flow = ControlFlow::Exit,
					Close::PageAsks => {}
					Close::AskHere => {
						if win::ask("服务器正在运行，关闭窗口会同时停止服务器。确定吗？") {
							let app = app.clone();
							rt.spawn(async move { app.shut_down().await });
						}
					}
				},
				Event::UserEvent(UserEvent::Quit) => *flow = ControlFlow::Exit,
				_ => {}
			}
		});
	}
}
