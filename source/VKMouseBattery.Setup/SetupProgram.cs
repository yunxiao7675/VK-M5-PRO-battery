using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace VkMouseBattery.Setup
{
    internal static class SetupProgram
    {
        private const string AppFolderName = "VKMouseBattery";
        private const string DisplayName = "VK 鼠标电量监控";
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\VKMouseBattery";
        private const string RunValueName = "VKMouseBattery";
        private const string ShowPanelEventName = "Local\\VKMouseBattery.ShowPanel.";
        private const string PayloadResourceName = "VKMouseBattery.Payload.exe";
        private const string PayloadConfigResourceName = "VKMouseBattery.Payload.exe.config";

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct RtlOsVersionInfoEx
        {
            public int dwOSVersionInfoSize;
            public int dwMajorVersion;
            public int dwMinorVersion;
            public int dwBuildNumber;
            public int dwPlatformId;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string szCSDVersion;
            public ushort wServicePackMajor;
            public ushort wServicePackMinor;
            public ushort wSuiteMask;
            public byte wProductType;
            public byte wReserved;
        }

        [DllImport("ntdll.dll")]
        private static extern int RtlGetVersion(ref RtlOsVersionInfoEx versionInfo);

        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                if (args.Length > 0 && String.Equals(args[0], "--check-platform", StringComparison.OrdinalIgnoreCase))
                    return args.Length == 1 && IsSupportedPlatform() ? 0 : 2;

                if (args.Length > 0 && String.Equals(args[0], "--extract", StringComparison.OrdinalIgnoreCase))
                {
                    if (args.Length != 2) throw new ArgumentException("用法：安装包.exe --extract <临时目录>");
                    ExtractPayload(Path.GetFullPath(args[1]));
                    return 0;
                }
                if (args.Length > 0 && String.Equals(args[0], "--delete-install", StringComparison.OrdinalIgnoreCase))
                {
                    DeleteInstallWorker(args);
                    return 0;
                }
                if ((args.Length > 0 && String.Equals(args[0], "/uninstall", StringComparison.OrdinalIgnoreCase)) ||
                    (args.Length == 0 && String.Equals(Path.GetFileName(Application.ExecutablePath), "Uninstall.exe", StringComparison.OrdinalIgnoreCase)))
                {
                    BeginUninstall();
                    return 0;
                }
                if (!IsSupportedPlatform())
                {
                    MessageBox.Show("此安装包仅支持 Windows 10/11 x64。", DisplayName,
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 2;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new InstallerForm());
                return 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show("操作未完成：\r\n" + ex.Message, DisplayName,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        private static bool IsSupportedPlatform()
        {
            if (!Environment.Is64BitOperatingSystem) return false;
            Version version = GetActualWindowsVersion();
            return version != null && version.Major >= 10;
        }

        private static Version GetActualWindowsVersion()
        {
            try
            {
                var versionInfo = new RtlOsVersionInfoEx
                {
                    dwOSVersionInfoSize = Marshal.SizeOf(typeof(RtlOsVersionInfoEx))
                };
                if (RtlGetVersion(ref versionInfo) == 0)
                    return new Version(versionInfo.dwMajorVersion, versionInfo.dwMinorVersion, versionInfo.dwBuildNumber);
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            catch (ExternalException) { }

            return Environment.OSVersion.Version;
        }

        private static string DefaultInstallDirectory
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", AppFolderName); }
        }

        private static string GetRegisteredInstallDirectory()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(UninstallKey))
                {
                    string value = key == null ? null : key.GetValue("InstallLocation") as string;
                    if (!String.IsNullOrWhiteSpace(value) && Directory.Exists(value)) return Path.GetFullPath(value);
                }
            }
            catch { }
            return null;
        }

        private static void ExtractPayload(string target)
        {
            Directory.CreateDirectory(target);
            string output = Path.Combine(target, "VKMouseBattery.exe");
            using (Stream input = Assembly.GetExecutingAssembly().GetManifestResourceStream(PayloadResourceName))
            {
                if (input == null) throw new InvalidOperationException("安装包中未找到应用程序文件。");
                using (var file = new FileStream(output, FileMode.Create, FileAccess.Write, FileShare.None)) input.CopyTo(file);
            }

            string configOutput = Path.Combine(target, "VKMouseBattery.exe.config");
            using (Stream input = Assembly.GetExecutingAssembly().GetManifestResourceStream(PayloadConfigResourceName))
            {
                if (input == null) throw new InvalidOperationException("安装包中未找到应用程序 DPI 配置。");
                using (var file = new FileStream(configOutput, FileMode.Create, FileAccess.Write, FileShare.None)) input.CopyTo(file);
            }
        }

        private static void Install(bool startAtLogin, bool launchAfterInstall, string install)
        {
            install = Path.GetFullPath(install.Trim());
            string oldInstall = GetRegisteredInstallDirectory();
            StopInstalledProcesses();
            if (oldInstall != null && !String.Equals(oldInstall.TrimEnd(Path.DirectorySeparatorChar), install.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
                RemoveOldInstall(oldInstall);
            Directory.CreateDirectory(install);
            string application = Path.Combine(install, "VKMouseBattery.exe");
            ExtractPayload(install);
            File.Copy(Application.ExecutablePath, Path.Combine(install, "Uninstall.exe"), true);
            CreateShortcuts(application);
            RegisterUninstall(install);
            SetStartup(startAtLogin, application);
            if (launchAfterInstall)
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + application + "\"")
                    { UseShellExecute = true, WorkingDirectory = install });
        }

        private static void StopInstalledProcesses()
        {
            bool shutdownRequested = false;
            try
            {
                using (EventWaitHandle signal = EventWaitHandle.OpenExisting(ShowPanelEventName + Environment.UserName))
                {
                    signal.Set();
                    shutdownRequested = true;
                }
            }
            catch (WaitHandleCannotBeOpenedException) { }
            catch (UnauthorizedAccessException) { }

            if (shutdownRequested)
            {
                DateTime deadline = DateTime.UtcNow.AddSeconds(8);
                while (DateTime.UtcNow < deadline)
                {
                    Process[] remaining = Process.GetProcessesByName("VKMouseBattery");
                    bool anyRunning = false;
                    foreach (Process process in remaining)
                    {
                        try { if (!process.HasExited) anyRunning = true; }
                        catch (InvalidOperationException) { }
                        finally { process.Dispose(); }
                    }
                    if (!anyRunning) return;
                    Thread.Sleep(250);
                }
            }

            // Compatibility fallback for pre-1.1.1 instances that do not support the shutdown signal.
            foreach (Process process in Process.GetProcessesByName("VKMouseBattery"))
            {
                try
                {
                    if (!process.HasExited)
                    {
                        process.Kill();
                        if (!process.WaitForExit(5000))
                            throw new InvalidOperationException("旧版程序仍在运行，请在任务管理器中结束 VKMouseBattery.exe 后重试。");
                    }
                }
                catch (InvalidOperationException ex)
                {
                    if (ex.Message.StartsWith("旧版程序", StringComparison.Ordinal)) throw;
                }
                catch (System.ComponentModel.Win32Exception ex)
                {
                    throw new InvalidOperationException("无法停止旧版进程（PID " + process.Id + "，Windows 错误 " + ex.NativeErrorCode + "）。请在任务管理器中结束 VKMouseBattery.exe，或以相同权限运行安装包。");
                }
                finally { process.Dispose(); }
            }
        }

        private static void RemoveOldInstall(string install)
        {
            string app = Path.Combine(install, "VKMouseBattery.exe");
            string config = app + ".config";
            string uninstaller = Path.Combine(install, "Uninstall.exe");
            if (File.Exists(app)) File.Delete(app);
            if (File.Exists(config)) File.Delete(config);
            if (File.Exists(uninstaller)) File.Delete(uninstaller);
            try { if (Directory.Exists(install) && Directory.GetFileSystemEntries(install).Length == 0) Directory.Delete(install); } catch { }
        }

        private static void SetStartup(bool enabled, string application)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (key == null) throw new InvalidOperationException("无法写入当前用户开机启动项。");
                if (enabled) key.SetValue(RunValueName, "\"" + application + "\" --autostart", RegistryValueKind.String);
                else key.DeleteValue(RunValueName, false);
            }
        }

        private static void RegisterUninstall(string install)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                if (key == null) throw new InvalidOperationException("无法创建卸载信息。");
                key.SetValue("DisplayName", DisplayName, RegistryValueKind.String);
                key.SetValue("DisplayVersion", "1.1.2", RegistryValueKind.String);
                key.SetValue("Publisher", "VK 鼠标电量监控", RegistryValueKind.String);
                key.SetValue("InstallLocation", install, RegistryValueKind.String);
                key.SetValue("DisplayIcon", Path.Combine(install, "Uninstall.exe") + ",0", RegistryValueKind.String);
                key.SetValue("UninstallString", "\"" + Path.Combine(install, "Uninstall.exe") + "\" /uninstall", RegistryValueKind.String);
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
        }

        private static void CreateShortcuts(string application)
        {
            string programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            string group = Path.Combine(programs, DisplayName);
            Directory.CreateDirectory(group);
            CreateShortcut(Path.Combine(group, DisplayName + ".lnk"), application, "", Path.GetDirectoryName(application));
            CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), DisplayName + ".lnk"),
                application, "", Path.GetDirectoryName(application));
            CreateShortcut(Path.Combine(group, "卸载 " + DisplayName + ".lnk"), Path.Combine(Path.GetDirectoryName(application), "Uninstall.exe"),
                "/uninstall", Path.GetDirectoryName(application));
        }

        private static void CreateShortcut(string shortcutPath, string target, string arguments, string workingDirectory)
        {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) throw new InvalidOperationException("系统未提供 Windows 快捷方式组件。");
            object shell = null;
            object shortcut = null;
            try
            {
                shell = Activator.CreateInstance(shellType);
                shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { shortcutPath });
                Type shortcutType = shortcut.GetType();
                shortcutType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { target });
                shortcutType.InvokeMember("Arguments", BindingFlags.SetProperty, null, shortcut, new object[] { arguments });
                shortcutType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { workingDirectory });
                shortcutType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { DisplayName });
                shortcutType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { target + ",0" });
                shortcutType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
            }
            finally
            {
                if (shortcut != null && Marshal.IsComObject(shortcut)) Marshal.FinalReleaseComObject(shortcut);
                if (shell != null && Marshal.IsComObject(shell)) Marshal.FinalReleaseComObject(shell);
            }
        }

        private static void BeginUninstall()
        {
            string currentDirectory = Path.GetFullPath(Path.GetDirectoryName(Application.ExecutablePath));
            string expected = GetRegisteredInstallDirectory();
            if (expected == null || !String.Equals(currentDirectory.TrimEnd(Path.DirectorySeparatorChar), expected.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show("卸载信息与当前程序位置不匹配，无法安全卸载。", DisplayName,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            DialogResult result = MessageBox.Show("确定卸载 VK 鼠标电量监控吗？\r\n\r\n最近 7 天的电量历史将保留。",
                DisplayName, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (result != DialogResult.Yes) return;

            string install = expected;
            string uninstallExe = Path.Combine(install, "Uninstall.exe");
            DeleteRegistryValue(RunKey, RunValueName);
            DeleteShortcuts();
            string worker = Path.Combine(Path.GetTempPath(), "VKMouseBattery-Uninstall-" + Guid.NewGuid().ToString("N") + ".exe");
            File.Copy(uninstallExe, worker, false);
            string command = "--delete-install \"" + install + "\" \"" + worker + "\"";
            Process.Start(new ProcessStartInfo(worker, command) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden });
        }

        private static void DeleteInstallWorker(string[] args)
        {
            if (args.Length != 3) return;
            string target = Path.GetFullPath(args[1]);
            string self = Path.GetFullPath(Application.ExecutablePath);
            if (!self.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase)) return;
            string registered = GetRegisteredInstallDirectory();
            if (registered == null || !String.Equals(target.TrimEnd(Path.DirectorySeparatorChar), registered.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase)) return;
            Thread.Sleep(900);
            try { if (Directory.Exists(target)) Directory.Delete(target, true); }
            catch (Exception ex)
            {
                MessageBox.Show("卸载程序文件未能全部删除：\r\n" + ex.Message, DisplayName,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            DeleteRegistryTree(UninstallKey);
            try { MoveFileEx(self, null, 0x4); } catch { }
        }

        private static void DeleteShortcuts()
        {
            string group = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), DisplayName);
            string desktop = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), DisplayName + ".lnk");
            try { if (File.Exists(desktop)) File.Delete(desktop); } catch { }
            try { if (Directory.Exists(group)) Directory.Delete(group, true); } catch { }
        }

        private static void DeleteRegistryValue(string subkey, string valueName)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(subkey, true))
                    if (key != null) key.DeleteValue(valueName, false);
            }
            catch { }
        }

        private static void DeleteRegistryTree(string subkey)
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(subkey, false); } catch { }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "MoveFileExW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool MoveFileEx(string existingFileName, string newFileName, uint flags);

        private sealed class InstallerForm : Form
        {
            private readonly CheckBox _startup = new CheckBox();
            private readonly CheckBox _launch = new CheckBox();
            private readonly Button _install = new Button();
            private readonly Label _status = new Label();
            private readonly TextBox _installPath = new TextBox();
            private bool _busy;

            public InstallerForm()
            {
                Text = "安装 VK 鼠标电量监控";
                StartPosition = FormStartPosition.CenterScreen;
                FormBorderStyle = FormBorderStyle.FixedDialog;
                MaximizeBox = false;
                MinimizeBox = false;
                ShowInTaskbar = true;
                ClientSize = new System.Drawing.Size(480, 320);
                BackColor = System.Drawing.Color.White;
                Font = new System.Drawing.Font("Segoe UI", 9f);

                var title = new Label
                {
                    Text = "VK 鼠标电量监控",
                    Font = new System.Drawing.Font("Segoe UI", 19f, System.Drawing.FontStyle.Bold),
                    ForeColor = System.Drawing.Color.FromArgb(34, 47, 67),
                    AutoSize = true,
                    Location = new System.Drawing.Point(30, 25)
                };
                var description = new Label
                {
                    Text = "为 VK M5 PRO 2.4G 鼠标提供系统托盘电量显示与 7 天历史。\r\n应用安装到当前 Windows 用户目录，无需管理员权限。",
                    AutoSize = true,
                    ForeColor = System.Drawing.Color.FromArgb(99, 111, 130),
                    Location = new System.Drawing.Point(33, 75)
                };
                var pathLabel = new Label
                {
                    Text = "安装位置：",
                    AutoSize = true,
                    ForeColor = System.Drawing.Color.FromArgb(83, 95, 115),
                    Location = new System.Drawing.Point(33, 133)
                };
                _installPath.Text = GetRegisteredInstallDirectory() ?? DefaultInstallDirectory;
                _installPath.Location = new System.Drawing.Point(33, 155);
                _installPath.Size = new System.Drawing.Size(350, 24);
                var browse = new Button { Text = "浏览…", Location = new System.Drawing.Point(390, 153), Size = new System.Drawing.Size(60, 26) };
                browse.Click += delegate
                {
                    using (var dialog = new FolderBrowserDialog { Description = "选择 VK 鼠标电量监控的安装目录", SelectedPath = _installPath.Text, ShowNewFolderButton = true })
                        if (dialog.ShowDialog(this) == DialogResult.OK) _installPath.Text = dialog.SelectedPath;
                };
                _startup.Text = "登录 Windows 时自动启动（推荐）";
                _startup.Checked = true;
                _startup.AutoSize = true;
                _startup.Location = new System.Drawing.Point(33, 192);
                _launch.Text = "安装完成后打开应用";
                _launch.Checked = true;
                _launch.AutoSize = true;
                _launch.Location = new System.Drawing.Point(33, 221);
                _install.Text = "安装";
                _install.Size = new System.Drawing.Size(118, 36);
                _install.Location = new System.Drawing.Point(330, 260);
                _install.FlatStyle = FlatStyle.Flat;
                _install.FlatAppearance.BorderSize = 0;
                _install.BackColor = System.Drawing.Color.FromArgb(43, 112, 205);
                _install.ForeColor = System.Drawing.Color.White;
                _install.Font = new System.Drawing.Font("Segoe UI", 9f, System.Drawing.FontStyle.Bold);
                _install.Click += InstallClicked;
                _status.AutoSize = true;
                _status.ForeColor = System.Drawing.Color.FromArgb(119, 130, 148);
                _status.Location = new System.Drawing.Point(33, 270);
                Controls.Add(title);
                Controls.Add(description);
                Controls.Add(pathLabel);
                Controls.Add(_installPath);
                Controls.Add(browse);
                Controls.Add(_startup);
                Controls.Add(_launch);
                Controls.Add(_install);
                Controls.Add(_status);
                AcceptButton = _install;
            }

            private void InstallClicked(object sender, EventArgs e)
            {
                if (_busy) return;
                _busy = true;
                _install.Enabled = false;
                _install.Text = "正在安装…";
                _status.Text = "正在安装…";
                try
                {
                    if (String.IsNullOrWhiteSpace(_installPath.Text)) throw new InvalidOperationException("请选择安装目录。");
                    Install(_startup.Checked, _launch.Checked, _installPath.Text);
                    _status.Text = "安装完成";
                    MessageBox.Show(this, "安装完成。\r\n\r\n可从桌面或开始菜单打开应用。", DisplayName,
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    Close();
                }
                catch (Exception ex)
                {
                    _busy = false;
                    _install.Enabled = true;
                    _install.Text = "重试安装";
                    _status.Text = "安装未完成";
                    MessageBox.Show(this, "安装失败：\r\n" + ex.Message, DisplayName,
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }
    }
}
