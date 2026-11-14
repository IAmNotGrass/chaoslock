using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ChaoslockServer;

/// <summary>
/// A kill-on-close job: processes put in it die when this app exits, even if it crashes,
/// so a hidden server never outlives its window and keeps holding the port.
/// </summary>
static class JobObject {
	private static readonly Lazy<IntPtr> Job = new(Create);

	public static void Add(Process process) {
		if (!AssignProcessToJobObject(Job.Value, process.Handle))
			Log.Warn($"无法把服务器绑定到本程序（{new Win32Exception(Marshal.GetLastWin32Error()).Message}），关闭本程序时请确认服务器也已停止");
	}

	private static IntPtr Create() {
		var job = CreateJobObject(IntPtr.Zero, null);
		var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION {
			BasicLimitInformation = new JOBOBJECT_BASIC_LIMIT_INFORMATION { LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE },
		};
		int size = Marshal.SizeOf<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>();
		var ptr = Marshal.AllocHGlobal(size);
		try {
			Marshal.StructureToPtr(info, ptr, false);
			SetInformationJobObject(job, JobObjectExtendedLimitInformation, ptr, (uint)size);
		} finally {
			Marshal.FreeHGlobal(ptr);
		}
		return job; // intentionally never closed: closing it is what kills the server
	}

	private const int JobObjectExtendedLimitInformation = 9;
	private const uint JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x2000;

	[StructLayout(LayoutKind.Sequential)]
	private struct JOBOBJECT_BASIC_LIMIT_INFORMATION {
		public long PerProcessUserTimeLimit;
		public long PerJobUserTimeLimit;
		public uint LimitFlags;
		public UIntPtr MinimumWorkingSetSize;
		public UIntPtr MaximumWorkingSetSize;
		public uint ActiveProcessLimit;
		public UIntPtr Affinity;
		public uint PriorityClass;
		public uint SchedulingClass;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct IO_COUNTERS {
		public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount;
		public ulong ReadTransferCount, WriteTransferCount, OtherTransferCount;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION {
		public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
		public IO_COUNTERS IoInfo;
		public UIntPtr ProcessMemoryLimit;
		public UIntPtr JobMemoryLimit;
		public UIntPtr PeakProcessMemoryUsed;
		public UIntPtr PeakJobMemoryUsed;
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern IntPtr CreateJobObject(IntPtr lpJobAttributes, string? lpName);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool SetInformationJobObject(IntPtr hJob, int infoClass, IntPtr lpInfo, uint cbInfo);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool AssignProcessToJobObject(IntPtr hJob, IntPtr hProcess);
}
