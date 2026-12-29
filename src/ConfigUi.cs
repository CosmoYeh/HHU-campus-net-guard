using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace CampusNetGuard
{
    internal sealed class ServiceChoice
    {
        public string Key { get; private set; }
        public string Display { get; private set; }

        public ServiceChoice(string key, string display)
        {
            Key = key;
            Display = display;
        }

        public override string ToString()
        {
            return Display;
        }
    }

    internal sealed class ConfigForm : Form
    {
        private readonly TextBox _portal = new TextBox();
        private readonly ComboBox _service = new ComboBox();
        private readonly TextBox _profiles = new TextBox();
        private readonly TextBox _ssids = new TextBox();
        private readonly TextBox _username = new TextBox();
        private readonly TextBox _password = new TextBox();
        private readonly TextBox _passwordConfirm = new TextBox();
        private readonly CheckBox _disableIpv6 = new CheckBox();
        private readonly Label _status = new Label();
        private GuardConfig _config;

        public ConfigForm()
        {
            Text = "校园网自动认证 - 配置";
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(590, 462);
            Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
            AutoScaleMode = AutoScaleMode.Dpi;

            _config = LoadConfig();

            TableLayoutPanel layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.Padding = new Padding(20, 18, 20, 14);
            layout.ColumnCount = 2;
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 125F));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowCount = 10;
            for (int i = 0; i < 8; i++) layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46F));
            Controls.Add(layout);

            AddLabel(layout, "认证入口 URL", 0);
            AddFullControl(layout, _portal, 0);
            _portal.Text = _config.PortalUrl;

            AddLabel(layout, "运营商 / 出口", 1);
            AddFullControl(layout, _service, 1);
            _service.DropDownStyle = ComboBoxStyle.DropDownList;
            _service.Items.AddRange(new object[]
            {
                new ServiceChoice("_service_0", "校园网（_service_0）"),
                new ServiceChoice("_service_1", "中国移动（_service_1）"),
                new ServiceChoice("_service_2", "中国电信（_service_2）"),
                new ServiceChoice("_service_3", "中国联通（_service_3）")
            });
            SelectService(_config.Service);

            AddLabel(layout, "校园网配置名", 2);
            AddFullControl(layout, _profiles, 2);
            _profiles.Text = string.Join("，", _config.CampusProfiles ?? new string[0]);

            AddLabel(layout, "校园 Wi-Fi SSID", 3);
            AddFullControl(layout, _ssids, 3);
            _ssids.Text = string.Join("，", _config.CampusSsids ?? new string[0]);
            ToolTip tip = new ToolTip();
            tip.SetToolTip(_ssids, "可选。多个用逗号分隔；Windows 网络配置文件已经叫 Hohai University 时可留空。");

            AddLabel(layout, "校园网账号", 4);
            AddFullControl(layout, _username, 4);
            _username.Text = _config.Username ?? "";

            AddLabel(layout, "新密码", 5);
            AddFullControl(layout, _password, 5);
            _password.UseSystemPasswordChar = true;
            _password.Text = "";
            tip.SetToolTip(_password, "留空表示保持当前已保存的密码；只有想修改密码时才填写。");

            AddLabel(layout, "确认新密码", 6);
            AddFullControl(layout, _passwordConfirm, 6);
            _passwordConfirm.UseSystemPasswordChar = true;
            _passwordConfirm.Text = "";
            tip.SetToolTip(_passwordConfirm, "再次输入新密码；不修改密码时留空。");

            AddLabel(layout, "IPv6 设置", 7);
            AddFullControl(layout, _disableIpv6, 7);
            _disableIpv6.Text = "连接到校园网时禁用对应网卡的 IPv6";
            _disableIpv6.Checked = _config.DisableIpv6OnCampus;

            _status.AutoSize = false;
            _status.Dock = DockStyle.Fill;
            _status.ForeColor = Color.FromArgb(0, 90, 160);
            _status.TextAlign = ContentAlignment.MiddleLeft;
            _status.Text = "密码保存为 Windows DPAPI 密文。留空“新密码”可只修改账号或运营商。";
            layout.Controls.Add(_status, 0, 8);
            layout.SetColumnSpan(_status, 2);

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.Dock = DockStyle.Fill;
            buttons.FlowDirection = FlowDirection.RightToLeft;
            buttons.WrapContents = false;
            Button save = new Button();
            save.Text = "保存配置";
            save.Width = 105;
            save.Height = 32;
            save.Click += SaveClicked;
            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.Width = 85;
            cancel.Height = 32;
            cancel.DialogResult = DialogResult.Cancel;
            buttons.Controls.Add(save);
            buttons.Controls.Add(cancel);
            layout.Controls.Add(buttons, 0, 9);
            layout.SetColumnSpan(buttons, 2);

            AcceptButton = save;
            CancelButton = cancel;
        }

        private static GuardConfig LoadConfig()
        {
            try
            {
                if (File.Exists(Paths.ConfigFile))
                {
                    GuardConfig existing = Json.Deserialize<GuardConfig>(
                        File.ReadAllText(Paths.ConfigFile, Encoding.UTF8));
                    existing.Normalize();
                    return existing;
                }
            }
            catch { }
            GuardConfig fresh = new GuardConfig();
            fresh.Normalize();
            return fresh;
        }

        private static void AddLabel(TableLayoutPanel layout, string text, int row)
        {
            Label label = new Label();
            label.Text = text;
            label.Dock = DockStyle.Fill;
            label.TextAlign = ContentAlignment.MiddleLeft;
            layout.Controls.Add(label, 0, row);
        }

        private static void AddFullControl(TableLayoutPanel layout, Control control, int row)
        {
            control.Dock = DockStyle.Fill;
            control.Margin = new Padding(3, 7, 3, 5);
            layout.Controls.Add(control, 1, row);
        }

        private void SelectService(string key)
        {
            int index = 0;
            for (int i = 0; i < _service.Items.Count; i++)
            {
                ServiceChoice choice = (ServiceChoice)_service.Items[i];
                if (choice.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
                {
                    index = i;
                    break;
                }
            }
            _service.SelectedIndex = index;
        }

        private void SaveClicked(object sender, EventArgs e)
        {
            try
            {
                string portal = _portal.Text.Trim();
                Uri uri;
                if (!Uri.TryCreate(portal, UriKind.Absolute, out uri) ||
                    (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                    throw new InvalidOperationException("认证入口必须是有效的 http:// 或 https:// 地址。");

                string username = _username.Text.Trim();
                if (username.Length == 0) throw new InvalidOperationException("校园网账号不能为空。");

                string[] profiles = SplitList(_profiles.Text);
                if (profiles.Length == 0)
                    throw new InvalidOperationException("至少填写一个校园网 Windows 网络配置名。");

                string newPassword = _password.Text;
                if (newPassword.Length > 0)
                {
                    if (!string.Equals(newPassword, _passwordConfirm.Text, StringComparison.Ordinal))
                        throw new InvalidOperationException("两次输入的新密码不一致。");
                    _config.PasswordProtected = Vault.Protect(newPassword);
                    if (Vault.Unprotect(_config.PasswordProtected) != newPassword)
                        throw new InvalidOperationException("新密码加密校验失败。");
                }
                else if (string.IsNullOrWhiteSpace(_config.PasswordProtected))
                {
                    throw new InvalidOperationException("尚未保存密码，请在“新密码”中输入校园网密码。");
                }
                else if (_passwordConfirm.Text.Length > 0)
                {
                    throw new InvalidOperationException("“新密码”为空时，“确认新密码”也应留空。");
                }

                ServiceChoice service = (ServiceChoice)_service.SelectedItem;
                _config.PortalUrl = portal;
                _config.Service = service.Key;
                _config.CampusProfiles = profiles;
                _config.CampusSsids = SplitList(_ssids.Text);
                _config.Username = username;
                _config.DisableIpv6OnCampus = _disableIpv6.Checked;
                _config.Normalize();

                Directory.CreateDirectory(Paths.DataDir);
                string temp = Paths.ConfigFile + ".tmp";
                File.WriteAllText(temp, Json.Serialize(_config), new UTF8Encoding(false));
                if (File.Exists(Paths.ConfigFile)) File.Replace(temp, Paths.ConfigFile, null);
                else File.Move(temp, Paths.ConfigFile);

                MessageBox.Show(
                    this,
                    "配置已保存。\r\n\r\n校园网后台程序会在下一次检查、网络切换或系统唤醒时自动读取新配置。",
                    "保存成功",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                _status.ForeColor = Color.Firebrick;
                _status.Text = "保存失败：" + ex.Message;
                MessageBox.Show(this, ex.Message, "无法保存配置", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private static string[] SplitList(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return new string[0];
            return value.Split(new[] { ',', '，', ';', '；' }, StringSplitOptions.RemoveEmptyEntries)
                        .Select(delegate(string s) { return s.Trim(); })
                        .Where(delegate(string s) { return s.Length > 0; })
                        .ToArray();
        }
    }

    internal static class ConfigUiProgram
    {
        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                if (args != null && args.Any(delegate(string a)
                {
                    return a.Equals("--selftest", StringComparison.OrdinalIgnoreCase);
                }))
                {
                    using (ConfigForm form = new ConfigForm()) { }
                    return 0;
                }
                Application.Run(new ConfigForm());
                return 0;
            }
            catch (Exception ex)
            {
                bool selfTest = args != null && args.Any(delegate(string a)
                {
                    return a.Equals("--selftest", StringComparison.OrdinalIgnoreCase);
                });
                if (selfTest)
                {
                    try
                    {
                        File.WriteAllText(
                            Path.Combine(Path.GetTempPath(), "CampusNetGuardConfig-selftest.log"),
                            ex.ToString(),
                            Encoding.UTF8);
                    }
                    catch { }
                    return 1;
                }
                MessageBox.Show(
                    "配置器启动失败：\r\n" + ex.Message,
                    "校园网自动认证",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return 1;
            }
        }
    }
}
