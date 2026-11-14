using System.ComponentModel;
using System.Runtime.InteropServices;

namespace ChaoslockServer;

/// <summary>
/// Types a command into the server's hidden console, the way the official Deadworks launcher
/// sends commands on Windows: attach to the server's console, write key events to CONIN$,
/// detach. The server echoes the command to its output, which arrives through the stdout pipe.
/// </summary>
/// <remarks>
/// The dedicated server on Windows doesn't open an RCON listener, and a piped stdin makes the
/// engine ignore input, so this is the one input path that works. This app has no console of
/// its own, so attaching to the server's is free; a process can only be attached to one console
/// at a time, hence the lock.
/// </remarks>
static class ConsoleInput {
	private static readonly Lock Gate = new();

	public static void SendLine(int pid, string line) {
		var records = new List<INPUT_RECORD>();
		foreach (char ch in line + "\r") {
			foreach (int down in (int[])[1, 0]) {
				records.Add(new INPUT_RECORD {
					EventType = KEY_EVENT,
					bKeyDown = down,
					wRepeatCount = 1,
					wVirtualKeyCode = ch == '\r' ? (ushort)0x0D : (ushort)0,
					UnicodeChar = ch,
				});
			}
		}
		var buffer = records.ToArray();

		lock (Gate) {
			FreeConsole();
			try {
				if (!AttachConsole((uint)pid))
					throw new Exception($"连接不到服务器控制台：{LastError()}");
				var h = CreateFile("CONIN$", GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
				if (h == INVALID_HANDLE_VALUE)
					throw new Exception($"打不开服务器控制台：{LastError()}");
				try {
					if (!WriteConsoleInput(h, buffer, (uint)buffer.Length, out _))
						throw new Exception($"无法向服务器控制台输入：{LastError()}");
				} finally {
					CloseHandle(h);
				}
			} finally {
				FreeConsole();
				ResetStdHandles();
			}
		}
	}

	/// <summary>
	/// Attaching to a console points this process's standard handles at it, and FreeConsole
	/// leaves them dangling. The next server would inherit that dead handle as its stdin, and a
	/// server whose stdin isn't null spams "GetLine: !GetNumberOfConsoleInputEvents" and ignores
	/// every command. Null is what a window app starts with, and what a server must get.
	/// </summary>
	public static void ResetStdHandles() {
		SetStdHandle(STD_INPUT_HANDLE, IntPtr.Zero);
		SetStdHandle(STD_OUTPUT_HANDLE, IntPtr.Zero);
		SetStdHandle(STD_ERROR_HANDLE, IntPtr.Zero);
	}

	private const int STD_INPUT_HANDLE = -10, STD_OUTPUT_HANDLE = -11, STD_ERROR_HANDLE = -12;

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool SetStdHandle(int nStdHandle, IntPtr hHandle);

	private static string LastError() => new Win32Exception(Marshal.GetLastWin32Error()).Message;

	private const ushort KEY_EVENT = 0x0001;
	private const uint GENERIC_READ = 0x80000000, GENERIC_WRITE = 0x40000000;
	private const uint FILE_SHARE_READ = 1, FILE_SHARE_WRITE = 2, OPEN_EXISTING = 3;
	private static readonly IntPtr INVALID_HANDLE_VALUE = new(-1);

	// INPUT_RECORD with its KEY_EVENT_RECORD union member laid out in place (20 bytes).
	[StructLayout(LayoutKind.Explicit, Size = 20)]
	private struct INPUT_RECORD {
		[FieldOffset(0)] public ushort EventType;
		[FieldOffset(4)] public int bKeyDown;
		[FieldOffset(8)] public ushort wRepeatCount;
		[FieldOffset(10)] public ushort wVirtualKeyCode;
		[FieldOffset(12)] public ushort wVirtualScanCode;
		[FieldOffset(14)] public ushort UnicodeChar;
		[FieldOffset(16)] public uint dwControlKeyState;
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool AttachConsole(uint dwProcessId);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool FreeConsole();

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern IntPtr CreateFile(string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);

	[DllImport("kernel32.dll", EntryPoint = "WriteConsoleInputW", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool WriteConsoleInput(IntPtr hConsoleInput, INPUT_RECORD[] lpBuffer, uint nLength, out uint lpNumberOfEventsWritten);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool CloseHandle(IntPtr hObject);
}
