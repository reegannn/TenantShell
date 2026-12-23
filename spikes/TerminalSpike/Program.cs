using System.Diagnostics;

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

    first.Expect("\u001b[", TimeSpan.FromSeconds(10)); // ConPTY emitted a VT control sequence.
    first.Send("[Console]::WriteLine(\"`e[31m\" + 'TS_' + 'RED' + \"`e[0m\")\r");
    first.Expect("TS_RED", TimeSpan.FromSeconds(10)); // Marker is assembled, so input echo cannot satisfy it.
    Console.WriteLine("vt_stream_and_output=pass");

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
