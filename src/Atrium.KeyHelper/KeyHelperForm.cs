// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Backup;
using Atrium.Tool.Cli;
using System.Runtime.InteropServices;
using Atrium.Tool.KeyHelper;

namespace Atrium.KeyHelper;

/// <summary>
/// The key helper window. The key is shown in a label (not selectable, never copied by the program) and nothing is written to the
/// clipboard, a file or a log; only the fingerprint is logged by the service. A key that exists is named, never replaced.
/// </summary>
/// <param name="flow">The rules.</param>
/// <param name="view">What the helper may do at start.</param>
internal sealed class KeyHelperForm : Form
{
    private const int EdgeSpace = 12;
    private const float KeyFontSize = 14F;
    private const int MinimumWidth = 640;
    private const uint ExcludeFromCapture = 0x11;
    private const int IdleCheckMilliseconds = 5000;

    private readonly KeyHelperFlow _flow;
    private readonly Label _message = new() { AutoSize = true, MaximumSize = new Size(MinimumWidth, 0) };
    private readonly Label _key = new() { AutoSize = true, Font = new Font(FontFamily.GenericMonospace, KeyFontSize, FontStyle.Bold) };
    private readonly TextBox _typed = new() { Dock = DockStyle.Top, Visible = false };
    private readonly Button _primary = new() { AutoSize = true, Visible = false };
    private readonly KeyDisplayClock _clock = new(TimeProvider.System, KeyDisplayClock.DefaultIdle);
    private readonly System.Windows.Forms.Timer _idleTimer = new() { Interval = IdleCheckMilliseconds };
    private PendingRecoveryKey? _pending;

    internal KeyHelperForm(KeyHelperFlow flow, KeyHelperView view)
    {
        _flow = flow;
        Text = KeyHelperTexts.Title;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        MinimumSize = new Size(MinimumWidth, 0);
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        KeyPreview = true;
        var layout = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, AutoSize = true, Padding = new Padding(EdgeSpace), WrapContents = false };
        layout.Controls.AddRange([_message, _key, _typed, _primary]);
        Controls.Add(layout);
        _primary.Click += (_, _) => OnPrimary();
        _idleTimer.Tick += (_, _) => WipeWhenIdle();
        _idleTimer.Start();
        KeyDown += (_, _) => _clock.Touch();
        MouseMove += (_, _) => _clock.Touch();
        _typed.TextChanged += (_, _) => _clock.Touch();
        Show(view);
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowDisplayAffinity(IntPtr window, uint affinity);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        SetWindowDisplayAffinity(Handle, ExcludeFromCapture);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _idleTimer.Dispose();
            _pending?.Dispose();
        }

        base.Dispose(disposing);
    }

    private void Show(KeyHelperView view)
    {
        _key.Text = string.Empty;
        _typed.Visible = false;
        _primary.Visible = false;
        switch (view.State)
        {
            case KeyHelperState.NotElevated:
                _message.Text = KeyHelperTexts.NotElevated;
                break;
            case KeyHelperState.NotInstalled:
                _message.Text = KeyHelperTexts.NotInstalled;
                break;
            case KeyHelperState.AlreadyConfirmed:
                _message.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture, KeyHelperTexts.AlreadyConfirmed, view.Fingerprint);
                break;
            default:
                _message.Text = KeyHelperTexts.ReadyToCreate;
                _primary.Text = KeyHelperTexts.Create;
                _primary.Visible = true;
                break;
        }
    }

    private void OnPrimary()
    {
        if (_pending is null)
        {
            Begin();
        }
        else
        {
            Complete(_pending);
        }
    }

    private void Begin()
    {
        try
        {
            _pending = _flow.Begin();
        }
        catch (Exception failure) when (failure is AtriumToolException or IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        {
            _message.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture, KeyHelperTexts.Failed, failure.Message);
            _primary.Visible = false;
            return;
        }

        _message.Text = KeyHelperTexts.KeyShown;
        _key.Text = _pending.Text;
        _clock.KeyShown();
        _typed.Visible = true;
        _primary.Text = KeyHelperTexts.Confirm;
        _typed.Focus();
    }

    private void WipeWhenIdle()
    {
        if (_pending is null || !_clock.IsExpired)
        {
            return;
        }

        _clock.KeyGone();
        _pending.Dispose();
        _pending = null;
        _key.Text = string.Empty;
        _typed.Clear();
        _typed.Visible = false;
        _message.Text = KeyHelperTexts.TimedOut;
        _primary.Text = KeyHelperTexts.Create;
        _primary.Visible = true;
    }

    private void Complete(PendingRecoveryKey pending)
    {
        if (!pending.Matches(_typed.Text))
        {
            _message.Text = KeyHelperTexts.NotConfirmed;
            return;
        }

        try
        {
            var report = _flow.Complete(pending, _typed.Text);
            _message.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture, KeyHelperTexts.Done, report.Describe());
        }
        catch (Exception failure) when (failure is AtriumToolException or IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        {
            _message.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture, KeyHelperTexts.Failed, failure.Message);
        }
        finally
        {
            _clock.KeyGone();
            _key.Text = string.Empty;
            _typed.Clear();
            _typed.Visible = false;
            _primary.Visible = false;
            pending.Dispose();
            _pending = null;
        }
    }
}
