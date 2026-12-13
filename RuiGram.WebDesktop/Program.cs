using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RuiGram.WebDesktop;

internal static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        var smoke = args.SequenceEqual(new[] { "--self-test" });
        using var form = new Messenger(smoke);
        Application.Run(form);
        return smoke && !form.Verified ? 1 : 0;
    }
}

internal sealed class Messenger : Form
{
    static readonly string Root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RuiGram", "WebDesktop");
    static readonly string Last = Path.Combine(Root, "last-server.txt");
    readonly TextBox address = new() { Dock = DockStyle.Fill, PlaceholderText = "https://…", Margin = new(8) };
    readonly Button connect = new() { Text = "Подключиться", AutoSize = true, Margin = new(6) };
    readonly Button change = new() { Text = "Сменить сервер", AutoSize = true, Margin = new(6), Visible = false };
    readonly Label caption = new() { Text = "RuiGram", Font = new("Segoe UI", 13, FontStyle.Bold),
        ForeColor = Color.FromArgb(25, 115, 177), Margin = new(12, 8, 8, 8), AutoSize = true };
    readonly Label notice = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter,
        Font = new("Segoe UI", 12), Padding = new(32), ForeColor = Color.FromArgb(50, 78, 105),
        Text = "Введите адрес своего сервера RuiGram и нажмите «Подключиться».\nДля локальной проверки укажите http://127.0.0.1:2398.\n\nИспользуйте только коды RuiGram." };
    readonly Panel main = new() { Dock = DockStyle.Fill, BackColor = Color.FromArgb(241, 247, 252) };
    WebView2? browser;
    public bool Verified { get; private set; }

    public Messenger(bool smoke)
    {
        Text = "RuiGram Web Desktop";
        Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Font = new("Segoe UI", 10);
        MinimumSize = new(680, 480);
        ClientSize = new(1136, 750);
        StartPosition = FormStartPosition.CenterScreen;
        var bar = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 4,
            RowCount = 1, BackColor = Color.White };
        bar.ColumnStyles.Add(new(SizeType.AutoSize));
        bar.ColumnStyles.Add(new(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new(SizeType.AutoSize));
        bar.ColumnStyles.Add(new(SizeType.AutoSize));
        bar.Controls.Add(caption, 0, 0);
        bar.Controls.Add(address, 1, 0);
        bar.Controls.Add(connect, 2, 0);
        bar.Controls.Add(change, 3, 0);
        main.Controls.Add(notice);
        Controls.Add(main);
        Controls.Add(bar);
        AcceptButton = connect;
        connect.Click += async (_, _) => await ConnectAsync();
        change.Click += (_, _) => ResetView("Выберите сервер. Сессия на предыдущем сервере сохранена.");
        Shown += async (_, _) => {
            if (smoke) { await SmokeAsync(); return; }
            try { if (File.Exists(Last)) address.Text = File.ReadAllText(Last); }
            catch (IOException) { notice.Text = "Не удалось прочитать адрес. Введите его вручную."; }
        };
    }

    static Uri? Origin(string input)
    {
        if (!Uri.TryCreate(input.Trim(), UriKind.Absolute, out var u)
            || u.UserInfo.Length != 0 || u.Query.Length != 0 || u.Fragment.Length != 0
            || u.AbsolutePath != "/" || u.Host.Length == 0
            || (u.Scheme != "https" && !(u.Scheme == "http" && u.IsLoopback))) return null;
        return u;
    }

    static bool SameOrigin(Uri expected, string target) =>
        Uri.TryCreate(target, UriKind.Absolute, out var u) && u.UserInfo.Length == 0
        && u.Scheme == expected.Scheme && u.IdnHost == expected.IdnHost && u.Port == expected.Port;

    static async Task<string> DiscoverAsync(Uri origin)
    {
        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
            { Timeout = TimeSpan.FromSeconds(12), MaxResponseContentBufferSize = 65536 };
        var body = await client.GetByteArrayAsync(new Uri(origin, "/owpengram/server-info"));
        using var json = JsonDocument.Parse(body);
        var obj = json.RootElement;
        if (obj.GetProperty("dc_id").GetInt32() < 1) throw new InvalidDataException();
        using var rsa = RSA.Create();
        var pem = obj.GetProperty("rsa_public_key_pem").GetString();
        if (pem == null || !pem.StartsWith("-----BEGIN RSA PUBLIC KEY-----")) throw new InvalidDataException();
        rsa.ImportFromPem(pem);
        if (rsa.KeySize != 2048) throw new InvalidDataException();
        return Convert.ToHexString(SHA256.HashData(rsa.ExportRSAPublicKey()));
    }

    async Task<WebView2> OpenBrowserAsync(string folder)
    {
        var env = await CoreWebView2Environment.CreateAsync(null, folder);
        var view = new WebView2 { Dock = DockStyle.Fill };
        browser = view;
        main.Controls.Add(view);
        view.BringToFront();
        await view.EnsureCoreWebView2Async(env);
        var settings = view.CoreWebView2.Settings;
        settings.AreHostObjectsAllowed = false;
        settings.IsWebMessageEnabled = false;
        settings.IsPasswordAutosaveEnabled = false;
        settings.IsGeneralAutofillEnabled = false;
        return view;
    }

    async Task ConnectAsync()
    {
        if (!connect.Enabled || browser != null) return;
        var origin = Origin(address.Text);
        if (origin == null) { notice.Text = "Нужен адрес HTTPS без пути и пароля. HTTP доступен только на этом компьютере."; return; }
        connect.Enabled = false;
        address.ReadOnly = true;
        address.Text = origin.AbsoluteUri;
        notice.Text = "Проверка сервера…";
        try
        {
            var fingerprint = await DiscoverAsync(origin);
            var id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(origin.AbsoluteUri)));
            var profile = Path.Combine(Root, id);
            Directory.CreateDirectory(profile);
            var pin = Path.Combine(profile, "rsa.sha256");
            if (File.Exists(pin))
            {
                if (File.ReadAllText(pin) != fingerprint)
                {
                    ResetView("Ключ сервера изменился. Подключение остановлено. Свяжитесь с владельцем сервера.");
                    return;
                }
            }
            else
            {
                if (MessageBox.Show(this, $"{origin.AbsoluteUri}\n\nSHA-256 ключа сервера\n{fingerprint}\n\nСверили отпечаток с владельцем сервера и доверяете адресу?",
                    "Первое подключение", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                { ResetView("Подключение отменено."); return; }
                using var writer = new StreamWriter(new FileStream(pin, FileMode.CreateNew, FileAccess.Write, FileShare.None));
                writer.Write(fingerprint);
            }
            var view = await OpenBrowserAsync(Path.Combine(profile, "browser"));
            view.CoreWebView2.NavigationStarting += (_, e) => { e.Cancel = !SameOrigin(origin, e.Uri); };
            view.CoreWebView2.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                if (!e.IsUserInitiated || !Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri)
                    || uri.UserInfo != "" || uri.Scheme is not ("https" or "http")) return;
                if (MessageBox.Show(this, $"Открыть {uri.IdnHost} в браузере?", "Внешняя ссылка",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    try { Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }); }
                    catch (System.ComponentModel.Win32Exception) { MessageBox.Show(this, "Не удалось открыть браузер."); }
                }
            };
            view.CoreWebView2.ServerCertificateErrorDetected += (_, e) => e.Action = CoreWebView2ServerCertificateErrorAction.Cancel;
            File.WriteAllText(Last, origin.AbsoluteUri);
            connect.Visible = false;
            change.Visible = true;
            AcceptButton = null;
            view.CoreWebView2.Navigate(origin.AbsoluteUri);
        }
        catch (WebView2RuntimeNotFoundException) { ResetView("Установите Microsoft Edge WebView2 Runtime и повторите подключение."); }
        catch (Exception) when (!IsDisposed) { ResetView("Не удалось открыть RuiGram. Проверьте адрес, сертификат, доступ к серверу и права на папку профиля."); }
    }

    void ResetView(string message)
    {
        browser?.Dispose();
        browser = null;
        notice.Text = message;
        address.ReadOnly = false;
        change.Visible = false;
        connect.Visible = connect.Enabled = true;
        AcceptButton = connect;
        address.Focus();
    }

    async Task SmokeAsync()
    {
        try
        {
            var origin = Origin("https://example.org:9443/")!;
            if (Origin("http://example.org/") != null || Origin("http://127.0.0.1:2398/") == null ||
                Origin("https://example.org@bad.example/") != null ||
                SameOrigin(origin, "https://example.org:443/") || !SameOrigin(origin, "https://example.org:9443/login"))
                throw new InvalidDataException();
            var view = await OpenBrowserAsync(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()));
            var ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            view.NavigationCompleted += (_, e) => ready.TrySetResult(e.IsSuccess);
            view.NavigateToString("<title>RuiGram</title>");
            Verified = await ready.Task.WaitAsync(TimeSpan.FromSeconds(25)) && view.CoreWebView2.DocumentTitle == "RuiGram";
        }
        catch (Exception e) { File.WriteAllText("self-test-error.txt", e.GetType().Name + " " + e.Message); }
        finally { Close(); }
    }
}
