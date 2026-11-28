using System.Windows;
using D7M.Core;
using Forms = System.Windows.Forms;

namespace D7M;

/// <summary>Notification-area icon with quick service controls.</summary>
public sealed class Tray : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly MainWindow _win;
    private bool _ballooned;

    public Tray(MainWindow win, Bridge bridge)
    {
        _win = win;
        var stream = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/d7m.ico"))!.Stream;
        _icon = new Forms.NotifyIcon { Icon = new System.Drawing.Icon(stream), Text = "D7M Services", Visible = true };
        var menu = new Forms.ContextMenuStrip();
        menu.Opening += (_, _) => Build(menu, bridge);
        Build(menu, bridge);
        _icon.ContextMenuStrip = menu;
        _icon.DoubleClick += (_, _) => _win.Dispatcher.Invoke(_win.BringToFront);
    }

    private void Build(Forms.ContextMenuStrip menu, Bridge bridge)
    {
        menu.Items.Clear();
        menu.Items.Add("Open D7M Services", null, (_, _) => _win.Dispatcher.Invoke(_win.BringToFront));
        menu.Items.Add(new Forms.ToolStripSeparator());
        foreach (var (key, name) in new[] { ("apache", "Apache"), ("maria", "MariaDB") })
        {
            SvcStatus s;
            try { s = ServiceManager.Status(key); } catch { continue; }
            if (!s.Installed) continue;
            var item = new Forms.ToolStripMenuItem($"{name} · {(s.Running ? "running" : "stopped")}");
            item.DropDownItems.Add(s.Running ? "Stop" : "Start", null, (_, _) => Bg.Run(async () =>
            {
                if (s.Running) await ServiceManager.StopAsync(key); else await ServiceManager.StartAsync(key);
                bridge.EmitServices();
            }, $"{name} from tray"));
            var restart = item.DropDownItems.Add("Restart", null, (_, _) => Bg.Run(async () => { await ServiceManager.RestartAsync(key); bridge.EmitServices(); }, $"{name} restart from tray"));
            restart.Enabled = s.Running;
            menu.Items.Add(item);
        }
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => _win.Dispatcher.Invoke(_win.ExitApp));
    }

    public void Balloon()
    {
        if (_ballooned) return;
        _ballooned = true;
        _icon.ShowBalloonTip(2500, "D7M Services", "Still running here. Right-click for Apache and MariaDB controls.", Forms.ToolTipIcon.None);
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
