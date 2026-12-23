using System.IO;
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

    public MainWindow() => InitializeComponent();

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
            TerminalView.NavigationCompleted += (_, args) =>
            {
                if (!args.IsSuccess || _shutdown.IsCancellationRequested)
                {
                    Status.Text = $"Renderer navigation failed: {args.WebErrorStatus}";
                    return;
                }
                try
                {
                    _shell = new PseudoConsoleProcess(_columns, _rows);
                    _outputPump = Task.Run(() => PumpOutput(_shutdown.Token));
                    Status.Text = "PowerShell local session · disposable visual probe · no tenant sign-in";
                }
                catch (Exception error)
                {
                    Status.Text = $"Shell launch failed: {error.Message}";
                }
            };
            TerminalView.CoreWebView2.Navigate(PageUrl);
        }
        catch (Exception error)
        {
            Status.Text = $"WebView2 startup failed: {error.Message}";
        }
    }

    private void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (_shell is null || !string.Equals(e.Source, PageUrl, StringComparison.OrdinalIgnoreCase))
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
                    if (data is { Length: > 0 and <= 8192 })
                        _shell.Send(data);
                    break;
                case "resize":
                    var columns = root.GetProperty("cols").GetInt32();
                    var rows = root.GetProperty("rows").GetInt32();
                    if (columns is >= 20 and <= 300 && rows is >= 5 and <= 100)
                    {
                        _columns = (short)columns;
                        _rows = (short)rows;
                        _shell.Resize(_columns, _rows);
                    }
                    break;
            }
        }
        catch (Exception error) when (error is JsonException or IOException or System.ComponentModel.Win32Exception)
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
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (!_shutdown.IsCancellationRequested && TerminalView.CoreWebView2 is not null)
                        _ = TerminalView.CoreWebView2.ExecuteScriptAsync(script);
                }));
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
            Dispatcher.BeginInvoke(new Action(() => Status.Text = $"Terminal output failed: {error.Message}"));
        }
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        _shutdown.Cancel();
        _outputPump?.Wait(TimeSpan.FromSeconds(1));
        _shell?.Dispose();
        _shutdown.Dispose();
    }
}
