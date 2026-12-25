namespace ClipMate;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        // 剪贴板 API 与 WinForms 都需要 STA
        ApplicationConfiguration.Initialize();

        // 单实例：重复启动时唤起已有实例
        if (!Core.AppLifecycle.TryAcquireSingleInstance())
        {
            Core.ClipDiag.Log("service: 已有实例在运行，本次启动直接退出（单实例保护）");
            MessageBox.Show("ClipMate 已在运行，请查看系统托盘图标。", "ClipMate",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

        // ---- 退出路径埋点 ----
        // 目的：日后能区分"正常退出"与"被外部强杀"。
        // 注意 TerminateProcess 强杀时不会执行任何托管代码，因此强杀的特征就是
        // 日志在某个时刻突然中断、且看不到下面这些退出记录。
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
            Core.ClipDiag.Log("service: 进程正在退出（ProcessExit 事件）");
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Core.ClipDiag.Log($"FATAL: 未处理异常，进程将终止 | IsTerminating={e.IsTerminating} | {e.ExceptionObject}");
        Application.ApplicationExit += (_, _) =>
            Core.ClipDiag.Log("service: 消息循环结束（ApplicationExit）");

        Application.ThreadException += (_, e) =>
        {
            Core.ClipDiag.Log($"ERROR: UI 线程未处理异常 | {e.Exception}");
            MessageBox.Show("发生未处理的异常：" + e.Exception.Message, "ClipMate",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        };

        var service = new Core.ClipboardService();

        var mainForm = new UI.MainForm(service);

        // 托盘图标
        var tray = new NotifyIcon
        {
            Text = "ClipMate 剪贴板历史",
            Visible = true
        };
        tray.Icon = LoadIcon();

        var menu = new ContextMenuStrip();
        var showItem = new ToolStripMenuItem("显示主窗口");
        showItem.Click += (_, _) => { mainForm.Show(); mainForm.WindowState = FormWindowState.Normal; mainForm.Activate(); mainForm.FocusSearch(); };
        var settingsItem = new ToolStripMenuItem("设置");
        settingsItem.Click += (_, _) => mainForm.ShowSettings();
        var cleanupItem = new ToolStripMenuItem("立即清理");
        cleanupItem.Click += (_, _) =>
        {
            var r = service.TryCleanup();
            MessageBox.Show($"清理完成：删除 {r.deleted} 条。\n数据库 {r.before:N0} B → {r.after:N0} B",
                "清理结果", MessageBoxButtons.OK, MessageBoxIcon.Information);
        };

        // 诊断入口：某些工具截图后条目不进列表时，让用户能直接把日志打开查看/反馈
        var diagItem = new ToolStripMenuItem("打开剪贴板诊断日志");
        diagItem.Click += (_, _) =>
        {
            try
            {
                if (!File.Exists(Core.ClipDiag.LogPath))
                {
                    File.WriteAllText(Core.ClipDiag.LogPath, "（暂无测试记录，请先复制/截图一次再打开）\r\n");
                }
                System.Diagnostics.Process.Start(
                    new System.Diagnostics.ProcessStartInfo("notepad.exe", Core.ClipDiag.LogPath)
                    {
                        UseShellExecute = true
                    });
            }
            catch (Exception ex)
            {
                MessageBox.Show("打开日志失败：" + ex.Message, "ClipMate",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        };

        var exitItem = new ToolStripMenuItem("退出");
        exitItem.Click += (_, _) => mainForm.ReallyClose();
        menu.Items.Add(showItem);
        menu.Items.Add(settingsItem);
        menu.Items.Add(cleanupItem);
        menu.Items.Add(diagItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exitItem);

        tray.ContextMenuStrip = menu;
        tray.DoubleClick += (_, _) => { mainForm.Show(); mainForm.WindowState = FormWindowState.Normal; mainForm.Activate(); mainForm.FocusSearch(); };

        mainForm.AttachTray(tray, settingsItem);

        // 启动监听
        service.StartWatching();

        Application.Run(mainForm);

        Core.ClipDiag.Log("service: Application.Run 已返回，开始清理");
        tray.Visible = false;
        tray.Dispose();
        service.Dispose();
        Core.AppLifecycle.ReleaseSingleInstance();
        Core.ClipDiag.Log("service: 清理完成，进程即将结束（正常退出）");
    }

    private static Icon LoadIcon()
    {
        try
        {
            // 从 exe 本身提取图标（ApplicationIcon 已嵌入），免额外资源文件
            return Icon.ExtractAssociatedIcon(Application.ExecutablePath)
                ?? SystemIcons.Application;
        }
        catch { /* 回退到系统图标 */ }
        return SystemIcons.Application;
    }
}
