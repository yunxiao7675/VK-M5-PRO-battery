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
                if (args.Length > 0 && String.Equals(args[0], "/uninstall", StringComparison.OrdinalIgnoreCase))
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

        private static string InstallDirectory
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", AppFolderName); }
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

        private static void Install(bool startAtLogin, bool launchAfterInstall)
        {
            string install = InstallDirectory;
            Directory.CreateDirectory(install);
            string application = Path.Combine(install, "VKMouseBattery.exe");
            ExtractPayload(install);
            File.Copy(Application.ExecutablePath, Path.Combine(install, "Uninstall.exe"), true);
            CreateShortcuts(application);
            RegisterUninstall(install);
            SetStartup(startAtLogin, application);
            if (launchAfterInstall)
                Process.Start(new ProcessStartInfo(application) { UseShellExecute = true, WorkingDirectory = install });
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
                key.SetValue("DisplayVersion", "1.0.0", RegistryValueKind.String);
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
            string expected = Path.GetFullPath(InstallDirectory);
            if (!String.Equals(currentDirectory.TrimEnd(Path.DirectorySeparatorChar), expected.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show("为保护文件安全，卸载程序只能清理其标准单用户安装目录。", DisplayName,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            DialogResult result = MessageBox.Show("确定卸载 VK 鼠标电量监控吗？\r\n\r\n最近 7 天的电量历史将保留。",
                DisplayName, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (result != DialogResult.Yes) return;

            string install = expected;
            string uninstallExe = Path.Combine(install, "Uninstall.exe");
            DeleteRegistryValue(RunKey, RunValueName);
            DeleteRegistryTree(UninstallKey);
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
            string expected = Path.GetFullPath(InstallDirectory);
            string self = Path.GetFullPath(Application.ExecutablePath);
            if (!String.Equals(target.TrimEnd(Path.DirectorySeparatorChar), expected.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase)) return;
            if (!self.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase)) return;
            Thread.Sleep(900);
            try { if (Directory.Exists(target)) Directory.Delete(target, true); }
            catch (Exception ex)
            {
                MessageBox.Show("卸载程序文件未能全部删除：\r\n" + ex.Message, DisplayName,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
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
                    Text = "安装位置：" + InstallDirectory,
                    AutoSize = false,
                    Size = new System.Drawing.Size(414, 36),
                    ForeColor = System.Drawing.Color.FromArgb(83, 95, 115),
                    Location = new System.Drawing.Point(33, 133)
                };
                _startup.Text = "登录 Windows 时自动启动（推荐）";
                _startup.Checked = true;
                _startup.AutoSize = true;
                _startup.Location = new System.Drawing.Point(33, 182);
                _launch.Text = "安装完成后打开应用";
                _launch.Checked = true;
                _launch.AutoSize = true;
                _launch.Location = new System.Drawing.Point(33, 211);
                _install.Text = "安装";
                _install.Size = new System.Drawing.Size(118, 36);
                _install.Location = new System.Drawing.Point(330, 250);
                _install.FlatStyle = FlatStyle.Flat;
                _install.FlatAppearance.BorderSize = 0;
                _install.BackColor = System.Drawing.Color.FromArgb(43, 112, 205);
                _install.ForeColor = System.Drawing.Color.White;
                _install.Font = new System.Drawing.Font("Segoe UI", 9f, System.Drawing.FontStyle.Bold);
                _install.Click += InstallClicked;
                _status.AutoSize = true;
                _status.ForeColor = System.Drawing.Color.FromArgb(119, 130, 148);
                _status.Location = new System.Drawing.Point(33, 260);
                Controls.Add(title);
                Controls.Add(description);
                Controls.Add(pathLabel);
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
                _status.Text = "正在写入当前用户安装目录…";
                try
                {
                    Install(_startup.Checked, _launch.Checked);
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
