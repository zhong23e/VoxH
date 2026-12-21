static class ControlMain {
    [STAThread]
    static int Main(string[] args) {
        if (args.Contains("/probe")) return Bridge.Check(Bridge.Ready) && Bridge.Fetch() ? 0 : 11;
        ApplicationConfiguration.Initialize();
        using var icon = Art.ShellMark(Art.DarkTaskbar(), SystemInformation.IconSize.Width);
        if (args.Contains("/render")||args.Contains("/render-en")) {
            Language.Select(args.Contains("/render-en"),true);
            using var ui = new WebSettingsForm(icon, renderMode: true);
            Application.Run(ui);
            return Environment.ExitCode;
        }
        using var single = new Mutex(true, @"Local\ZhongVoice_Control_2", out bool first);
        if (!first) { Bridge.Signal(args.Contains("/updates")?"OpenUpdates":Bridge.Activate); return 0; }
        if (!Bridge.Check(Bridge.Ready)) {
            try { Bridge.Launch(Bridge.EnginePath, "/quiet"); }
            catch { MessageBox.Show(Language.English?"Place VoxH.exe in the same folder as Settings.":"没有找到同目录下的 VoxH.exe，请将两个程序放在一起。", "VoxH"); return 3; }
        }
        using var uiForm = new WebSettingsForm(icon);
        var handle = uiForm.Handle;
        using var bridge = new Bridge();
        bridge.Flag(Bridge.Settings).Set();
        bridge.Listen(Bridge.Activate, uiForm, () => {
            if (uiForm.WindowState == FormWindowState.Minimized) uiForm.WindowState = FormWindowState.Normal;
            uiForm.Activate();
        });
        bridge.Listen("OpenUpdates",uiForm,uiForm.ShowDownloads);
        bridge.Listen(Bridge.Changed, uiForm, () => Bridge.Fetch());
        Bridge.Fetch();
        Application.Run(uiForm);
        return 0;
    }
}
