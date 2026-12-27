using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace PaddockMaster.AcceptanceTests;

/// <summary>A program running in a real terminal that nobody sees: keys go in, screen output comes out.</summary>
internal abstract class PseudoTerminal : IDisposable
{
    public abstract Stream Input { get; }

    public abstract Stream Output { get; }

    public abstract bool WaitForExit(TimeSpan timeout, out int exitCode);

    public abstract void Dispose();

    public static PseudoTerminal Start(string program, IReadOnlyList<string> arguments, int columns, int rows)
    {
        if (OperatingSystem.IsWindows())
        {
            return new WindowsTerminal(program, arguments, columns, rows);
        }

        return OperatingSystem.IsLinux()
            ? new LinuxTerminal(program, arguments, columns, rows)
            : throw new PlatformNotSupportedException("The acceptance tests run on Windows and Linux.");
    }

    /// <summary>util-linux's <c>script</c> gives the program a terminal and passes both directions through.</summary>
    private sealed class LinuxTerminal : PseudoTerminal
    {
        private readonly Process _process;

        public LinuxTerminal(string program, IReadOnlyList<string> arguments, int columns, int rows)
        {
            static string Quote(string text) => "'" + text.Replace("'", "'\\''") + "'";
            string command = $"stty cols {columns} rows {rows} -echo; exec " +
                string.Join(' ', arguments.Prepend(program).Select(Quote));
            var start = new ProcessStartInfo("script")
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                UseShellExecute = false
            };
            foreach (string argument in new[] { "-q", "-e", "-f", "-c", command, "/dev/null" })
            {
                start.ArgumentList.Add(argument);
            }

            start.Environment["TERM"] = "xterm-256color";
            start.Environment["COLORTERM"] = "truecolor";
            start.Environment["LANG"] = "C.UTF-8";
            _process = Process.Start(start) ?? throw new InvalidOperationException("Could not start script.");
        }

        public override Stream Input => _process.StandardInput.BaseStream;

        public override Stream Output => _process.StandardOutput.BaseStream;

        public override bool WaitForExit(TimeSpan timeout, out int exitCode)
        {
            bool exited = _process.WaitForExit((int)timeout.TotalMilliseconds);
            exitCode = exited ? _process.ExitCode : -1;
            return exited;
        }

        public override void Dispose()
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
                _process.WaitForExit();
            }

            _process.Dispose();
        }
    }

    /// <summary>The Windows pseudo console (ConPTY).</summary>
    private sealed class WindowsTerminal : PseudoTerminal
    {
        private const uint ExtendedStartupInfo = 0x00080000;
        private const int UseStandardHandles = 0x00000100;
        private static readonly IntPtr PseudoConsoleAttribute = 0x00020016;

        private readonly IntPtr _console;
        private readonly ProcessInformation _process;
        private bool _disposed;

        public WindowsTerminal(string program, IReadOnlyList<string> arguments, int columns, int rows)
        {
            Check(CreatePipe(out SafeFileHandle inputRead, out SafeFileHandle inputWrite, IntPtr.Zero, 0));
            Check(CreatePipe(out SafeFileHandle outputRead, out SafeFileHandle outputWrite, IntPtr.Zero, 0));
            Marshal.ThrowExceptionForHR(CreatePseudoConsole(
                new Coord { X = (short)columns, Y = (short)rows }, inputRead, outputWrite, 0, out _console));
            inputRead.Dispose();
            outputWrite.Dispose();
            Input = new FileStream(inputWrite, FileAccess.Write, 1);
            Output = new FileStream(outputRead, FileAccess.Read, 1);

            IntPtr size = IntPtr.Zero;
            InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref size);
            IntPtr attributes = Marshal.AllocHGlobal(size);
            try
            {
                Check(InitializeProcThreadAttributeList(attributes, 1, 0, ref size));
                Check(UpdateProcThreadAttribute(
                    attributes, 0, PseudoConsoleAttribute, _console, IntPtr.Size, IntPtr.Zero, IntPtr.Zero));
                var startup = new StartupInfoEx { Attributes = attributes };
                startup.Info.Size = Marshal.SizeOf<StartupInfoEx>();
                // Empty handles: otherwise the game would inherit the test runner's redirected ones.
                startup.Info.Flags = UseStandardHandles;
                string command = string.Join(' ', arguments.Prepend(program).Select(part => $"\"{part}\""));
                Check(CreateProcess(
                    null, command.ToCharArray().Append('\0').ToArray(), IntPtr.Zero, IntPtr.Zero, false,
                    ExtendedStartupInfo, IntPtr.Zero, null, ref startup, out _process));
                DeleteProcThreadAttributeList(attributes);
            }
            finally
            {
                Marshal.FreeHGlobal(attributes);
            }
        }

        public override Stream Input { get; }

        public override Stream Output { get; }

        public override bool WaitForExit(TimeSpan timeout, out int exitCode)
        {
            exitCode = -1;
            return WaitForSingleObject(_process.Process, (uint)timeout.TotalMilliseconds) == 0 &&
                GetExitCodeProcess(_process.Process, out exitCode);
        }

        public override void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (!WaitForExit(TimeSpan.Zero, out _))
            {
                TerminateProcess(_process.Process, 1);
            }

            // Closing the console ends its output, which lets the reader finish.
            ClosePseudoConsole(_console);
            CloseHandle(_process.Thread);
            CloseHandle(_process.Process);
            Input.Dispose();
        }

        private static void Check(bool succeeded)
        {
            if (!succeeded)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Coord
        {
            public short X;
            public short Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct StartupInfo
        {
            public int Size;
            public IntPtr Reserved;
            public IntPtr Desktop;
            public IntPtr Title;
            public int X;
            public int Y;
            public int XSize;
            public int YSize;
            public int XCountChars;
            public int YCountChars;
            public int FillAttribute;
            public int Flags;
            public short ShowWindow;
            public short Reserved2Size;
            public IntPtr Reserved2;
            public IntPtr StandardInput;
            public IntPtr StandardOutput;
            public IntPtr StandardError;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct StartupInfoEx
        {
            public StartupInfo Info;
            public IntPtr Attributes;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ProcessInformation
        {
            public IntPtr Process;
            public IntPtr Thread;
            public int ProcessId;
            public int ThreadId;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CreatePipe(out SafeFileHandle read, out SafeFileHandle write, IntPtr attributes, int size);

        [DllImport("kernel32.dll")]
        private static extern int CreatePseudoConsole(Coord size, SafeFileHandle input, SafeFileHandle output, uint flags, out IntPtr console);

        [DllImport("kernel32.dll")]
        private static extern void ClosePseudoConsole(IntPtr console);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, int flags, ref IntPtr size);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool UpdateProcThreadAttribute(
            IntPtr list, uint flags, IntPtr attribute, IntPtr value, IntPtr size, IntPtr previous, IntPtr returnSize);

        [DllImport("kernel32.dll")]
        private static extern void DeleteProcThreadAttributeList(IntPtr list);

        [DllImport("kernel32.dll", EntryPoint = "CreateProcessW", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CreateProcess(
            string? application, char[] command, IntPtr processAttributes, IntPtr threadAttributes, bool inherit,
            uint flags, IntPtr environment, string? directory, ref StartupInfoEx startup, out ProcessInformation process);

        [DllImport("kernel32.dll")]
        private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

        [DllImport("kernel32.dll")]
        private static extern bool GetExitCodeProcess(IntPtr process, out int exitCode);

        [DllImport("kernel32.dll")]
        private static extern bool TerminateProcess(IntPtr process, uint exitCode);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);
    }
}
