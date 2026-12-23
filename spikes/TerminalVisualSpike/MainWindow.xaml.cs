using System.IO;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace TerminalVisualSpike;

public partial class MainWindow : Window
{
    private const string PageUrl = "https://ts-spike.local/index.html";
    private readonly CancellationTokenSource _shutdown = new();
    private PseudoConsoleProcess? _shell;
    private Task? _outputPump;
    private short _columns = 80;
    private short _rows = 25;
    private readonly string? _smokeResultPath;
    private int _smokeExitCode;
    private bool _closeRequested;

    public MainWindow()
    {
        InitializeComponent();
        Application.Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var arguments = Environment.GetCommandLineArgs();
        var resultArgument = Array.IndexOf(arguments, "--smoke-result");
        if (resultArgument >= 0 && resultArgument + 1 < arguments.Length)
            _smokeResultPath = arguments[resultArgument + 1];
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            var profile = Path.Combine(Path.GetTempPath(), "TenantShell-TerminalVisualSpike-WebView2");
            var environment = await CoreWebView2Environment.CreateAsync(null, profile);
            await TerminalView.EnsureCoreWebView2Async(environment);
            TerminalView.CoreWebView2.Settings.AreDevToolsEnabled = false;
            TerminalView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            TerminalView.CoreWebView2.Settings.AreHostObjectsAllowed = false;
            TerminalView.CoreWebView2.SetVirtualHostNameToFolderMapping(
                "ts-spike.local", Path.Combine(AppContext.BaseDirectory, "Assets"),
                CoreWebView2HostResourceAccessKind.DenyCors);
            TerminalView.CoreWebView2.NavigationStarting += (_, args) =>
            {
                if (!string.Equals(args.Uri, PageUrl, StringComparison.OrdinalIgnoreCase))
                    args.Cancel = true;
            };
            TerminalView.CoreWebView2.WebMessageReceived += OnMessage;
            TerminalView.NavigationCompleted += async (_, args) =>
            {
                if (!args.IsSuccess || _shutdown.IsCancellationRequested)
                {
                    Status.Text = $"Renderer navigation failed: {args.WebErrorStatus}";
                    if (_smokeResultPath is not null)
                    {
                        RecordSmoke(Status.Text);
                        FinishSmoke(1);
                    }
                    return;
                }
                try
                {
                    _shell = new PseudoConsoleProcess(_columns, _rows);
                    _outputPump = Task.Run(() => PumpOutput(_shutdown.Token));
                    Status.Text = "PowerShell local session · disposable visual probe · no tenant sign-in";
                    if (_smokeResultPath is not null)
                        await RunSmokeAsync();
                }
                catch (Exception error)
                {
                    Status.Text = $"Shell launch failed: {error.Message}";
                    if (_smokeResultPath is not null)
                    {
                        RecordSmoke(Status.Text);
                        FinishSmoke(1);
                    }
                }
            };
            TerminalView.CoreWebView2.Navigate(PageUrl);
        }
        catch (Exception error)
        {
            Status.Text = $"WebView2 startup failed: {error.Message}";
            if (_smokeResultPath is not null)
            {
                RecordSmoke(Status.Text);
                FinishSmoke(1);
            }
        }
    }

    private async Task RunSmokeAsync()
    {
        try
        {
            RecordSmoke($"shell_pid={_shell!.ProcessId}");
            var initialSize = await TerminalView.CoreWebView2.ExecuteScriptAsync("window.terminalSize()");
            RecordSmoke($"initial_size={initialSize}");

            var input = JsonSerializer.Serialize(new { kind = "input", data = "Write-Output ('TS_' + 'VISUAL_READY')\r" });
            await TerminalView.CoreWebView2.ExecuteScriptAsync($"chrome.webview.postMessage({input});");
            var observed = false;
            for (var attempt = 0; attempt < 100; attempt++)
            {
                await Task.Delay(100);
                var result = await TerminalView.CoreWebView2.ExecuteScriptAsync("window.terminalText()");
                if (JsonSerializer.Deserialize<string>(result)?.Contains("TS_VISUAL_READY", StringComparison.Ordinal) == true)
                {
                    observed = true;
                    break;
                }
            }
            if (!observed)
                throw new TimeoutException("PowerShell output did not reach the xterm.js buffer within 10 seconds.");
            RecordSmoke("wpf_webview_conpty_roundtrip=pass");

            string accessibility = string.Empty;
            for (var attempt = 0; attempt < 20; attempt++)
            {
                accessibility = await TerminalView.CoreWebView2.ExecuteScriptAsync("window.accessibilityState()");
                using var latest = JsonDocument.Parse(accessibility);
                if (latest.RootElement.GetProperty("liveContainsMarker").GetBoolean())
                    break;
                await Task.Delay(100);
            }
            RecordSmoke($"accessibility_state={accessibility}");
            using (var state = JsonDocument.Parse(accessibility))
            {
                if (!state.RootElement.GetProperty("treePresent").GetBoolean()
                    || state.RootElement.GetProperty("ariaLive").GetString() != "assertive"
                    || state.RootElement.GetProperty("rowCount").GetInt32() == 0)
                    throw new InvalidOperationException("xterm.js accessibility DOM was not created.");
            }
            RecordSmoke("accessibility_dom=pass");

            Width += 200;
            await Task.Delay(500);
            var resized = await TerminalView.CoreWebView2.ExecuteScriptAsync("window.terminalSize()");
            RecordSmoke($"resized_size={resized}");
            if (resized == initialSize)
                throw new InvalidOperationException("The xterm.js dimensions did not change after resizing the WPF window.");
            RecordSmoke("wpf_resize=pass");
            FinishSmoke(0);
        }
        catch (Exception error)
        {
            RecordSmoke($"visual_smoke_failed={error.GetType().Name}: {error.Message}");
            FinishSmoke(1);
        }
    }

    private void RecordSmoke(string message)
    {
        if (_smokeResultPath is not null)
            File.AppendAllText(_smokeResultPath, message + Environment.NewLine);
    }

    private void FinishSmoke(int code)
    {
        if (_closeRequested)
            return;
        _closeRequested = true;
        _smokeExitCode = code;
        Close();
    }

    private void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!string.Equals(e.Source, PageUrl, StringComparison.OrdinalIgnoreCase))
            return;
        try
        {
            using var message = JsonDocument.Parse(e.WebMessageAsJson);
            var root = message.RootElement;
            if (!root.TryGetProperty("kind", out var kind))
                return;
            switch (kind.GetString())
            {
                case "input":
                    var data = root.GetProperty("data").GetString();
                    if (_shell is not null && data is { Length: > 0 and <= 8192 })
                        _shell.Send(data);
                    break;
                case "resize":
                    var columns = root.GetProperty("cols").GetInt32();
                    var rows = root.GetProperty("rows").GetInt32();
                    if (columns is >= 20 and <= 300 && rows is >= 5 and <= 100)
                    {
                        _columns = (short)columns;
                        _rows = (short)rows;
                        _shell?.Resize(_columns, _rows);
                    }
                    break;
            }
        }
        catch (Exception error)
        {
            Status.Text = $"Terminal I/O failed: {error.Message}";
        }
    }

    private async Task PumpOutput(CancellationToken cancellation)
    {
        var decoder = Encoding.UTF8.GetDecoder();
        try
        {
            while (!cancellation.IsCancellationRequested)
            {
                var bytes = _shell!.ReadAvailable();
                if (bytes.Length == 0)
                {
                    await Task.Delay(20, cancellation);
                    continue;
                }
                var chars = new char[bytes.Length + 2];
                var count = decoder.GetChars(bytes, 0, bytes.Length, chars, 0, false);
                if (count == 0)
                    continue;
                var script = $"window.terminalWrite({JsonSerializer.Serialize(new string(chars, 0, count))});";
                var render = await Dispatcher.InvokeAsync(() =>
                    _shutdown.IsCancellationRequested || TerminalView.CoreWebView2 is null
                        ? Task.FromResult(string.Empty)
                        : TerminalView.CoreWebView2.ExecuteScriptAsync(script));
                await render;
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (Exception error) when (cancellation.IsCancellationRequested)
        {
            _ = error;
        }
        catch (Exception error)
        {
            await Dispatcher.InvokeAsync(() => Status.Text = $"Terminal output failed: {error.Message}");
        }
    }

    private async void Window_Closed(object? sender, EventArgs e)
    {
        try
        {
            _shutdown.Cancel();
            if (_outputPump is not null)
                await _outputPump;
            var pid = _shell?.ProcessId ?? 0;
            _shell?.Dispose();
            if (_smokeResultPath is not null && pid != 0)
            {
                try
                {
                    using var process = Process.GetProcessById(pid);
                    if (!process.HasExited)
                    {
                        RecordSmoke("window_close_cleanup=fail");
                        _smokeExitCode = 1;
                    }
                    else
                        RecordSmoke("window_close_cleanup=pass");
                }
                catch (ArgumentException)
                {
                    RecordSmoke("window_close_cleanup=pass");
                }
            }
        }
        catch (Exception error)
        {
            RecordSmoke($"window_close_failed={error.GetType().Name}: {error.Message}");
            _smokeExitCode = 1;
        }
        finally
        {
            _shutdown.Dispose();
            RecordSmoke($"visual_smoke_exit={_smokeExitCode}");
            Application.Current.Shutdown(_smokeExitCode);
        }
    }
}
