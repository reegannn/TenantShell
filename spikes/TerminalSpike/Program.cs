using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

// Disposable TS-SPIKE-001 probe. This is not application terminal code.
if (!OperatingSystem.IsWindows())
{
    Console.Error.WriteLine("ConPTY probe requires Windows.");
    return 2;
}

try
{
    var commandPrompt = Environment.GetEnvironmentVariable("ComSpec")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe");
    using (var control = new PseudoConsoleProcess(80, 25, commandPrompt, "/Q /K echo TS_BOOT"))
    {
        control.Expect("TS_BOOT\u001b[", TimeSpan.FromSeconds(20));
        control.Send("echo TS_CMD_READY\r");
        control.Expect("TS_CMD_READY", TimeSpan.FromSeconds(20));
        control.Send("exit\r");
        control.ExpectExit(TimeSpan.FromSeconds(10));
    }
    Console.WriteLine("cmd_conpty_control=pass");

    using var first = new PseudoConsoleProcess(100, 30);
    first.Send("Write-Output 'TS_READY'\r");
    first.Expect("TS_READY\r\n", TimeSpan.FromSeconds(20));
    using var second = new PseudoConsoleProcess(100, 30);
    second.Send("Write-Output 'TS_READY'\r");
    second.Expect("TS_READY\r\n", TimeSpan.FromSeconds(20));
    Console.WriteLine("interactive_input_output=pass");

    first.Send("Write-Output \"TS_PID=$PID\"\r");
    second.Send("Write-Output \"TS_PID=$PID\"\r");
    var firstPid = first.ExpectMatch(@"TS_PID=(\d+)\r\n", TimeSpan.FromSeconds(10)).Groups[1].Value;
    var secondPid = second.ExpectMatch(@"TS_PID=(\d+)\r\n", TimeSpan.FromSeconds(10)).Groups[1].Value;
    if (firstPid == secondPid)
        throw new InvalidOperationException("Two tabs reported the same PowerShell PID.");
    Console.WriteLine($"independent_processes=pass pids={firstPid},{secondPid}");

    first.Send("Write-Output ('TS_PSRL=' + [bool](Get-Module PSReadLine))\r");
    first.Expect("TS_PSRL=True\r\n", TimeSpan.FromSeconds(10));
    Console.WriteLine("psreadline_loaded=pass");

    first.Send("Write-Output 'TS_UNICODE_漢字_🙂'\r");
    first.Expect("TS_UNICODE_漢字_🙂\r\n", TimeSpan.FromSeconds(10));
    Console.WriteLine("unicode_roundtrip=pass");

    first.Send("Write-Output \"`e[31mTS_RED`e[0m\"\r");
    first.ExpectMatch("\u001b\\[31m[\\s\\S]{0,20}TS_RED\u001b\\[(?:0)?m", TimeSpan.FromSeconds(10));
    Console.WriteLine("ansi_vt_output=pass");

    first.Send("$probeAnswer = Read-Host -Prompt 'TS_PROMPT'; Write-Output \"TS_PROMPT_RESPONSE=$probeAnswer\"\r");
    first.Expect("TS_PROMPT: ", TimeSpan.FromSeconds(10));
    first.Send("sample\r");
    first.Expect("TS_PROMPT_RESPONSE=sample\r\n", TimeSpan.FromSeconds(10));
    Console.WriteLine("native_prompt=pass");

    first.Resize(120, 35);
    first.Send("Write-Output \"TS_WIDTH=$($Host.UI.RawUI.WindowSize.Width)\"\r");
    var width = first.ExpectMatch(@"TS_WIDTH=(\d+)\r\n", TimeSpan.FromSeconds(10)).Groups[1].Value;
    if (width != "120")
        throw new InvalidOperationException($"PowerShell reported width {width} after resize, expected 120.");
    Console.WriteLine("resize=pass width=120");

    var timer = Stopwatch.StartNew();
    first.Send("Start-Sleep -Seconds 30\r");
    Thread.Sleep(500); // Give the command time to enter execution before interrupting.
    var interruptOffset = first.Bookmark();
    first.Send(new byte[] { 3 }); // ETX / Ctrl+C through the terminal input pipe.
    first.ExpectMatchFrom(@"PS [^\r\n]*> ", interruptOffset, TimeSpan.FromSeconds(10));
    first.Send("Write-Output ('TS_AFTER_' + 'CTRL_C')\r");
    first.Expect("TS_AFTER_CTRL_C", TimeSpan.FromSeconds(10));
    if (timer.Elapsed > TimeSpan.FromSeconds(15))
        throw new InvalidOperationException("Ctrl+C did not cancel the running command promptly.");
    Console.WriteLine($"ctrl_c=pass elapsed_ms={timer.ElapsedMilliseconds}");

    first.Send("exit\r");
    first.ExpectExit(TimeSpan.FromSeconds(10));
    second.Send("Write-Output 'TS_STILL_ALIVE'\r");
    second.Expect("TS_STILL_ALIVE\r\n", TimeSpan.FromSeconds(10));
    second.Send("exit\r");
    second.ExpectExit(TimeSpan.FromSeconds(10));
    Console.WriteLine("exit_cleanup_and_other_tab=pass");
    return 0;
}

catch (Exception error)
{
    Console.Error.WriteLine($"ConPTY probe failed: {error.GetType().Name}: {error.Message}");
    return 1;
}

internal sealed class PseudoConsoleProcess : IDisposable
{
    private const uint ExtendedStartupInfoPresent = 0x00080000;
    private const uint ProcThreadAttributePseudoConsole = 0x00020016;
    private readonly MemoryStream _output = new();
    private readonly byte[] _buffer = new byte[8192];
    private IntPtr _pseudoConsole;
    private IntPtr _inputReader;
    private IntPtr _inputWriter;
    private IntPtr _outputReader;
    private IntPtr _outputWriter;
    private IntPtr _process;
    private IntPtr _thread;
    private IntPtr _attributes;
    private bool _exited;

    public PseudoConsoleProcess(short columns, short rows, string? shellPath = null, string? arguments = null)
    {
        try
        {
            Check(Native.CreatePipe(out _inputReader, out _inputWriter, IntPtr.Zero, 0), "CreatePipe input");
            Check(Native.CreatePipe(out _outputReader, out _outputWriter, IntPtr.Zero, 0), "CreatePipe output");
            int result = Native.CreatePseudoConsole(new Coord(columns, rows), _inputReader, _outputWriter, 0, out _pseudoConsole);
            if (result != 0)
                throw new Win32Exception(result, $"CreatePseudoConsole HRESULT 0x{result:X8}");

            nint size = 0;
            Native.InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref size);
            _attributes = Marshal.AllocHGlobal(size);
            Check(Native.InitializeProcThreadAttributeList(_attributes, 1, 0, ref size), "InitializeProcThreadAttributeList");
            Check(Native.UpdateProcThreadAttribute(_attributes, 0, (nint)ProcThreadAttributePseudoConsole,
                _pseudoConsole, (nint)IntPtr.Size, IntPtr.Zero, IntPtr.Zero), "UpdateProcThreadAttribute");

            var startup = new StartupInfoEx
            {
                StartupInfo = new StartupInfo { Size = Marshal.SizeOf<StartupInfoEx>() },
                AttributeList = _attributes
            };
            var pwsh = shellPath ?? Environment.GetEnvironmentVariable("TS_SPIKE_PWSH_PATH")
                ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PowerShell", "7", "pwsh.exe");
            if (!File.Exists(pwsh))
                throw new FileNotFoundException("Shell executable was not found; set TS_SPIKE_PWSH_PATH for PowerShell 7.", pwsh);
            var command = new StringBuilder($"\"{pwsh}\" {arguments ?? "-NoLogo -NoProfile -NoExit"}");
            // The Actions runner gives this probe stdout/stderr pipes. Windows
            // console children can inherit those standard handles even with
            // bInheritHandles=false, hiding their output from the ConPTY pipe.
            var oldIn = Native.GetStdHandle(-10);
            var oldOut = Native.GetStdHandle(-11);
            var oldErr = Native.GetStdHandle(-12);
            ProcessInfo info;
            try
            {
                Check(Native.SetStdHandle(-10, IntPtr.Zero), "SetStdHandle stdin");
                Check(Native.SetStdHandle(-11, IntPtr.Zero), "SetStdHandle stdout");
                Check(Native.SetStdHandle(-12, IntPtr.Zero), "SetStdHandle stderr");
                Check(Native.CreateProcessW(pwsh, command, IntPtr.Zero, IntPtr.Zero, false,
                    ExtendedStartupInfoPresent, IntPtr.Zero, null, ref startup, out info), "CreateProcessW shell");
            }
            finally
            {
                Native.SetStdHandle(-10, oldIn);
                Native.SetStdHandle(-11, oldOut);
                Native.SetStdHandle(-12, oldErr);
            }
            _process = info.Process;
            _thread = info.Thread;
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Send(string text) => Send(Encoding.UTF8.GetBytes(text));

    public void Send(byte[] bytes)
    {
        Check(Native.WriteFile(_inputWriter, bytes, (uint)bytes.Length, out var written, IntPtr.Zero), "WriteFile");
        if (written != bytes.Length)
            throw new IOException("Short write to ConPTY input.");
    }

    public void Resize(short columns, short rows)
    {
        int result = Native.ResizePseudoConsole(_pseudoConsole, new Coord(columns, rows));
        if (result != 0)
            throw new Win32Exception(result, $"ResizePseudoConsole HRESULT 0x{result:X8}");
    }

    public void Expect(string value, TimeSpan timeout) => ExpectMatch(Regex.Escape(value), timeout);

    public long Bookmark()
    {
        Drain();
        return _output.Length;
    }

    public Match ExpectMatch(string pattern, TimeSpan timeout) => ExpectMatchFrom(pattern, 0, timeout);

    public Match ExpectMatchFrom(string pattern, long offset, TimeSpan timeout)
    {
        var timer = Stopwatch.StartNew();
        while (timer.Elapsed < timeout)
        {
            Drain();
            var text = Encoding.UTF8.GetString(_output.ToArray().AsSpan((int)offset));
            var match = Regex.Match(text, pattern, RegexOptions.CultureInvariant);
            if (match.Success)
                return match;
            Thread.Sleep(20);
        }
        var exited = Native.WaitForSingleObject(_process, 0) == 0;
        var exitCode = exited && Native.GetExitCodeProcess(_process, out var code) ? code.ToString() : "unknown";
        throw new TimeoutException($"Did not observe terminal pattern {pattern} within {timeout.TotalSeconds} seconds. Process exited: {exited}; exit code: {exitCode}. Bytes captured: {_output.Length}. Captured tail: {Tail()}");
    }

    public void ExpectExit(TimeSpan timeout)
    {
        if (Native.WaitForSingleObject(_process, (uint)timeout.TotalMilliseconds) != 0)
            throw new TimeoutException("PowerShell did not exit after the exit command.");
        _exited = true;
    }

    private void Drain()
    {
        while (Native.PeekNamedPipe(_outputReader, IntPtr.Zero, 0, IntPtr.Zero, out var available, IntPtr.Zero) && available > 0)
        {
            var length = Math.Min(available, (uint)_buffer.Length);
            Check(Native.ReadFile(_outputReader, _buffer, length, out var read, IntPtr.Zero), "ReadFile");
            _output.Write(_buffer, 0, (int)read);
            if (_output.Length > 1_000_000)
                throw new IOException("Terminal output exceeded the probe limit.");
        }
    }

    private string Tail()
    {
        var text = Encoding.UTF8.GetString(_output.ToArray());
        return text.Length <= 200 ? text : text[^200..];
    }

    private static void Check(bool success, string operation)
    {
        if (!success)
        {
            var code = Marshal.GetLastWin32Error();
            throw new Win32Exception(code, $"{operation} failed with Win32 error {code}");
        }
    }

    private static void Close(ref IntPtr handle)
    {
        if (handle != IntPtr.Zero)
        {
            Native.CloseHandle(handle);
            handle = IntPtr.Zero;
        }
    }

    public void Dispose()
    {
        if (_process != IntPtr.Zero && !_exited && Native.WaitForSingleObject(_process, 0) != 0)
        {
            Native.TerminateProcess(_process, 1);
            Native.WaitForSingleObject(_process, 3000);
        }
        Close(ref _thread);
        Close(ref _process);
        if (_pseudoConsole != IntPtr.Zero)
        {
            Native.ClosePseudoConsole(_pseudoConsole);
            _pseudoConsole = IntPtr.Zero;
        }
        if (_attributes != IntPtr.Zero)
        {
            Native.DeleteProcThreadAttributeList(_attributes);
            Marshal.FreeHGlobal(_attributes);
            _attributes = IntPtr.Zero;
        }
        Close(ref _inputWriter);
        Close(ref _inputReader);
        Close(ref _outputReader);
        Close(ref _outputWriter);
        _output.Dispose();
    }
}

[StructLayout(LayoutKind.Sequential)]
internal readonly record struct Coord(short X, short Y);

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
internal struct StartupInfo
{
    public int Size;
    public string? Reserved;
    public string? Desktop;
    public string? Title;
    public int X, Y, XSize, YSize, XCountChars, YCountChars, FillAttribute, Flags;
    public short ShowWindow, Reserved2Size;
    public IntPtr Reserved2, StdInput, StdOutput, StdError;
}

[StructLayout(LayoutKind.Sequential)]
internal struct StartupInfoEx
{
    public StartupInfo StartupInfo;
    public IntPtr AttributeList;
}

[StructLayout(LayoutKind.Sequential)]
internal struct ProcessInfo
{
    public IntPtr Process;
    public IntPtr Thread;
    public int ProcessId;
    public int ThreadId;
}

internal static class Native
{
    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern IntPtr GetStdHandle(int standardHandle);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool SetStdHandle(int standardHandle, IntPtr handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool CreatePipe(out IntPtr read, out IntPtr write, IntPtr attributes, uint size);

    [DllImport("kernel32.dll")]
    internal static extern int CreatePseudoConsole(Coord size, IntPtr input, IntPtr output, uint flags, out IntPtr handle);

    [DllImport("kernel32.dll")]
    internal static extern int ResizePseudoConsole(IntPtr handle, Coord size);

    [DllImport("kernel32.dll")]
    internal static extern void ClosePseudoConsole(IntPtr handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool InitializeProcThreadAttributeList(IntPtr attributes, int count, int flags, ref nint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool UpdateProcThreadAttribute(IntPtr attributes, uint flags, nint attribute,
        IntPtr value, nint size, IntPtr previous, IntPtr returnSize);

    [DllImport("kernel32.dll")]
    internal static extern void DeleteProcThreadAttributeList(IntPtr attributes);

    [DllImport("kernel32.dll", EntryPoint = "CreateProcessW", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern bool CreateProcessW(string? application, StringBuilder commandLine,
        IntPtr processAttributes, IntPtr threadAttributes, bool inheritHandles, uint creationFlags,
        IntPtr environment, string? currentDirectory, ref StartupInfoEx startup, out ProcessInfo process);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool PeekNamedPipe(IntPtr pipe, IntPtr buffer, uint size, IntPtr bytesRead,
        out uint bytesAvailable, IntPtr bytesLeft);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool ReadFile(IntPtr file, byte[] buffer, uint bytesToRead, out uint bytesRead, IntPtr overlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool WriteFile(IntPtr file, byte[] buffer, uint bytesToWrite, out uint bytesWritten, IntPtr overlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool TerminateProcess(IntPtr process, uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool GetExitCodeProcess(IntPtr process, out uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool CloseHandle(IntPtr handle);
}
