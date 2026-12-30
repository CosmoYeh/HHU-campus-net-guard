using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace CampusNetGuard
{
    internal sealed class GuardConfig
    {
        public string PortalUrl { get; set; }
        public string LoginEndpoint { get; set; }
        public string Username { get; set; }
        public string PasswordProtected { get; set; }
        public string Service { get; set; }
        public string[] CampusProfiles { get; set; }
        public string[] CampusSsids { get; set; }
        public string[] AdapterPatterns { get; set; }
        public ProbeDefinition[] HttpProbes { get; set; }
        public string[] HttpsProbeUrls { get; set; }
        public string[] ProbeDomains { get; set; }
        public string[] IpProbeHosts { get; set; }
        public string[] FallbackDnsServers { get; set; }
        public bool ForceLeaseRepairOnCampusEntry { get; set; }
        public bool ResetDnsToDhcpOnFailure { get; set; }
        public bool DisableIpv6OnCampus { get; set; }
        public int TimeoutSeconds { get; set; }
        public int ProcessTimeoutSeconds { get; set; }
        public int MaxPortalRetries { get; set; }

        public GuardConfig()
        {
            PortalUrl = "http://eportal.hhu.edu.cn/";
            LoginEndpoint = "";
            Username = "";
            PasswordProtected = "";
            Service = "_service_1";
            CampusProfiles = new[] { "Hohai University" };
            CampusSsids = new string[0];
            AdapterPatterns = new string[0];
            HttpProbes = new[]
            {
                new ProbeDefinition("http://www.msftconnecttest.com/connecttest.txt", "Microsoft Connect Test"),
                new ProbeDefinition("http://www.msftncsi.com/ncsi.txt", "Microsoft NCSI")
            };
            HttpsProbeUrls = new[] { "https://www.baidu.com/", "https://www.qq.com/" };
            ProbeDomains = new[] { "www.douyin.com", "www.baidu.com" };
            IpProbeHosts = new[] { "223.5.5.5", "119.29.29.29" };
            FallbackDnsServers = new[] { "223.5.5.5", "119.29.29.29" };
            ForceLeaseRepairOnCampusEntry = true;
            ResetDnsToDhcpOnFailure = true;
            DisableIpv6OnCampus = true;
            TimeoutSeconds = 5;
            ProcessTimeoutSeconds = 75;
            MaxPortalRetries = 2;
            Normalize();
        }

        public void Normalize()
        {
            if (string.IsNullOrWhiteSpace(PortalUrl)) PortalUrl = "http://eportal.hhu.edu.cn/";
            if (string.IsNullOrWhiteSpace(Service)) Service = "_service_1";
            if (CampusProfiles == null) CampusProfiles = new string[0];
            if (CampusSsids == null) CampusSsids = new string[0];
            if (AdapterPatterns == null) AdapterPatterns = new string[0];
            if (HttpProbes == null || HttpProbes.Length == 0)
            {
                HttpProbes = new[]
                {
                    new ProbeDefinition("http://www.msftconnecttest.com/connecttest.txt", "Microsoft Connect Test"),
                    new ProbeDefinition("http://www.msftncsi.com/ncsi.txt", "Microsoft NCSI")
                };
            }
            if (HttpsProbeUrls == null) HttpsProbeUrls = new string[0];
            if (ProbeDomains == null) ProbeDomains = new string[0];
            if (IpProbeHosts == null) IpProbeHosts = new string[0];
            if (FallbackDnsServers == null) FallbackDnsServers = new string[0];
            if (TimeoutSeconds < 2) TimeoutSeconds = 2;
            if (ProcessTimeoutSeconds < 15) ProcessTimeoutSeconds = 15;
            if (MaxPortalRetries < 1) MaxPortalRetries = 1;
        }
    }

    internal sealed class ProbeDefinition
    {
        public string Url { get; set; }
        public string Expected { get; set; }

        public ProbeDefinition() { }

        public ProbeDefinition(string url, string expected)
        {
            Url = url;
            Expected = expected;
        }
    }

    internal sealed class RuntimeState
    {
        public bool OnCampus { get; set; }
        public string NetworkKey { get; set; }
        public DateTime LastRunUtc { get; set; }
        public DateTime LastSuccessUtc { get; set; }
        public DateTime LastAttemptUtc { get; set; }
        public string LastResult { get; set; }
        public string DisabledIpv6AdapterId { get; set; }
        public string DisabledIpv6AdapterName { get; set; }
        public string PendingIpv6RestoreAdapterName { get; set; }
        public string DnsManagedAdapterId { get; set; }
        public string DnsManagedAdapterName { get; set; }
    }

    internal sealed class ProcessResult
    {
        public int ExitCode;
        public string StdOut;
        public string StdErr;
        public bool TimedOut;
    }

    internal sealed class NetworkSnapshot
    {
        public string AdapterName;
        public string AdapterDescription;
        public string AdapterId;
        public string ProfileName;
        public string Ssid;
        public List<string> Ipv4Addresses = new List<string>();
        public List<string> Gateways = new List<string>();
        public List<string> DnsServers = new List<string>();
        public bool IsDhcp;
        public bool IsWireless;

        public string Key
        {
            get
            {
                return (AdapterId ?? AdapterName ?? "") + "|" + (ProfileName ?? "") + "|" + (Ssid ?? "");
            }
        }

        public bool HasUsableIp
        {
            get
            {
                return Ipv4Addresses.Any(delegate(string ip)
                {
                    return !ip.StartsWith("169.254.", StringComparison.Ordinal);
                });
            }
        }
    }

    internal sealed class HealthResult
    {
        public bool DnsOk;
        public bool IpOk;
        public bool InternetOk;
        public string PortalHintUrl;
        public StringBuilder Details = new StringBuilder();

        public bool Healthy
        {
            get { return DnsOk && InternetOk; }
        }
    }

    internal sealed class HttpFetchResult
    {
        public Uri FinalUri;
        public int StatusCode;
        public string Body;
        public string ContentType;
        public string Server;
    }

    internal sealed class LoginInfo
    {
        public bool AlreadyAuthenticated;
        public string PageUrl;
        public string QueryString;
        public bool PasswordEncrypt;
        public string RsaExponent;
        public string RsaModulus;
        public string UsernamePrefix;
        public bool UseUsernamePrefix;
        public string EffectiveService;
    }

    internal sealed class HttpSession
    {
        private readonly CookieContainer _cookies = new CookieContainer();
        private readonly GuardConfig _config;

        public HttpSession(GuardConfig config)
        {
            _config = config;
        }

        public HttpFetchResult Fetch(string url, int maxRedirects, bool readBody)
        {
            Uri current;
            if (!Uri.TryCreate(url, UriKind.Absolute, out current)) throw new UriFormatException("无效 URL: " + url);

            for (int redirect = 0; redirect <= maxRedirects; redirect++)
            {
                HttpWebRequest request = CreateRequest(current, "GET");
                HttpWebResponse response = null;
                try
                {
                    response = (HttpWebResponse)request.GetResponse();
                }
                catch (WebException ex)
                {
                    response = ex.Response as HttpWebResponse;
                    if (response == null) throw;
                }

                using (response)
                {
                    int code = (int)response.StatusCode;
                    string location = response.Headers["Location"];
                    if (code >= 300 && code < 400 && !string.IsNullOrEmpty(location) && redirect < maxRedirects)
                    {
                        current = new Uri(current, location);
                        continue;
                    }

                    string body = "";
                    if (readBody)
                    {
                        using (Stream stream = response.GetResponseStream())
                        {
                            if (stream != null)
                            {
                                using (MemoryStream memory = new MemoryStream())
                                {
                                    byte[] buffer = new byte[8192];
                                    int total = 0;
                                    int read;
                                    while ((read = stream.Read(buffer, 0, buffer.Length)) > 0 && total < 512 * 1024)
                                    {
                                        int allowed = Math.Min(read, 512 * 1024 - total);
                                        memory.Write(buffer, 0, allowed);
                                        total += allowed;
                                    }
                                    body = DecodeBody(memory.ToArray(), response.ContentType);
                                }
                            }
                        }
                    }

                    return new HttpFetchResult
                    {
                        // 手动跟随重定向时 ResponseUri 可能仍是首次请求地址，必须使用已解析到的 current。
                        FinalUri = current,
                        StatusCode = code,
                        Body = body,
                        ContentType = response.ContentType,
                        Server = response.Headers["Server"]
                    };
                }
            }

            throw new WebException("重定向次数过多");
        }

        public HttpFetchResult PostForm(string url, string body)
        {
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri)) throw new UriFormatException("无效登录接口: " + url);
            HttpWebRequest request = CreateRequest(uri, "POST");
            request.ContentType = "application/x-www-form-urlencoded; charset=UTF-8";
            byte[] data = Encoding.ASCII.GetBytes(body);
            request.ContentLength = data.Length;

            using (Stream requestStream = request.GetRequestStream())
            {
                requestStream.Write(data, 0, data.Length);
            }

            HttpWebResponse response;
            try
            {
                response = (HttpWebResponse)request.GetResponse();
            }
            catch (WebException ex)
            {
                response = ex.Response as HttpWebResponse;
                if (response == null) throw;
            }

            using (response)
            using (Stream stream = response.GetResponseStream())
            using (StreamReader reader = new StreamReader(stream ?? Stream.Null, Encoding.UTF8, true))
            {
                return new HttpFetchResult
                {
                    FinalUri = response.ResponseUri ?? uri,
                    StatusCode = (int)response.StatusCode,
                    Body = reader.ReadToEnd(),
                    ContentType = response.ContentType,
                    Server = response.Headers["Server"]
                };
            }
        }

        private HttpWebRequest CreateRequest(Uri uri, string method)
        {
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(uri);
            request.Method = method;
            request.AllowAutoRedirect = false;
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            request.Proxy = null;
            request.KeepAlive = false;
            request.ServicePoint.Expect100Continue = false;
            request.CookieContainer = _cookies;
            request.Timeout = _config.TimeoutSeconds * 1000;
            request.ReadWriteTimeout = _config.TimeoutSeconds * 1000;
            request.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/131.0 Safari/537.36 CampusNetGuard/1.0";
            request.Accept = "text/html,application/xhtml+xml,application/json;q=0.9,*/*;q=0.8";
            return request;
        }

        private static string DecodeBody(byte[] bytes, string contentType)
        {
            Encoding encoding = Encoding.UTF8;
            string hint = contentType ?? "";
            Match headerMatch = Regex.Match(hint, @"charset\s*=\s*([^;\s]+)", RegexOptions.IgnoreCase);
            if (headerMatch.Success) hint = headerMatch.Groups[1].Value.Trim('"', '\'');
            else
            {
                string ascii = Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, 4096));
                Match metaMatch = Regex.Match(ascii, @"charset\s*=\s*[""']?([A-Za-z0-9_\-]+)", RegexOptions.IgnoreCase);
                if (metaMatch.Success) hint = metaMatch.Groups[1].Value;
            }

            try
            {
                if (!string.IsNullOrEmpty(hint)) encoding = Encoding.GetEncoding(hint);
            }
            catch
            {
                if (Regex.IsMatch(hint, "(?i)gbk|gb2312|gb18030")) encoding = Encoding.GetEncoding("gb18030");
            }
            return encoding.GetString(bytes);
        }
    }

    internal static class Logger
    {
        private static readonly object Sync = new object();
        private static bool _quiet;

        public static void Initialize(bool quiet)
        {
            _quiet = quiet;
            try
            {
                Directory.CreateDirectory(Paths.DataDir);
                Directory.CreateDirectory(Paths.LogDir);
            }
            catch { }
        }

        public static void Info(string message) { Write("INFO", message, false); }
        public static void Warn(string message) { Write("WARN", message, false); }
        public static void Error(string message) { Write("ERROR", message, true); }

        private static void Write(string level, string message, bool forceConsole)
        {
            string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " [" + level + "] " + message;
            lock (Sync)
            {
                try
                {
                    string logPath = Paths.LogFile;
                    if (File.Exists(logPath) && new FileInfo(logPath).Length > 5 * 1024 * 1024)
                    {
                        string old = logPath + ".old";
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(logPath, old);
                    }
                    File.AppendAllText(logPath, line + Environment.NewLine, new UTF8Encoding(false));
                }
                catch { }
                if (!_quiet || forceConsole) Console.WriteLine(line);
            }
        }
    }

    internal static class Paths
    {
        public static readonly string DataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "CampusNetGuard");
        public static readonly string ConfigFile = Path.Combine(DataDir, "config.json");
        public static readonly string StateFile = Path.Combine(DataDir, "state.json");
        public static readonly string LogDir = Path.Combine(DataDir, "logs");
        public static readonly string LogFile = Path.Combine(LogDir, "guard.log");
    }

    internal static class Json
    {
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        public static string Serialize(object value)
        {
            return Serializer.Serialize(value);
        }

        public static T Deserialize<T>(string value)
        {
            return Serializer.Deserialize<T>(value);
        }
    }

    internal static class Vault
    {
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("CampusNetGuard.config.v1");

        public static string Protect(string password)
        {
            byte[] clear = Encoding.UTF8.GetBytes(password);
            byte[] cipher = ProtectedData.Protect(clear, Entropy, DataProtectionScope.LocalMachine);
            Array.Clear(clear, 0, clear.Length);
            return Convert.ToBase64String(cipher);
        }

        public static string Unprotect(string protectedValue)
        {
            if (string.IsNullOrWhiteSpace(protectedValue)) throw new InvalidOperationException("尚未保存密码");
            byte[] cipher = Convert.FromBase64String(protectedValue);
            byte[] clear = ProtectedData.Unprotect(cipher, Entropy, DataProtectionScope.LocalMachine);
            try { return Encoding.UTF8.GetString(clear); }
            finally { Array.Clear(clear, 0, clear.Length); }
        }
    }

    internal static class UrlEncoding
    {
        public static string EncodeUriComponent(string value)
        {
            if (value == null) return "";
            StringBuilder builder = new StringBuilder();
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') ||
                    c == '-' || c == '_' || c == '.' || c == '!' || c == '~' || c == '*' || c == '\'' ||
                    c == '(' || c == ')')
                {
                    builder.Append(c);
                    continue;
                }

                string part;
                if (char.IsHighSurrogate(c) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
                {
                    part = value.Substring(i, 2);
                    i++;
                }
                else part = c.ToString();

                foreach (byte b in Encoding.UTF8.GetBytes(part))
                {
                    builder.Append('%');
                    builder.Append(b.ToString("X2", CultureInfo.InvariantCulture));
                }
            }
            return builder.ToString();
        }

        public static string DoubleEncode(string value)
        {
            return EncodeUriComponent(EncodeUriComponent(value));
        }
    }

    internal static class ProcessRunner
    {
        public static ProcessResult Run(string fileName, string arguments, int timeoutSeconds)
        {
            ProcessStartInfo info = new ProcessStartInfo(fileName, arguments);
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;
            info.StandardOutputEncoding = Encoding.UTF8;
            info.StandardErrorEncoding = Encoding.UTF8;

            ProcessResult result = new ProcessResult();
            using (Process process = new Process())
            {
                process.StartInfo = info;
                StringBuilder stdout = new StringBuilder();
                StringBuilder stderr = new StringBuilder();
                process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
                {
                    if (e.Data != null) stdout.AppendLine(e.Data);
                };
                process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
                {
                    if (e.Data != null) stderr.AppendLine(e.Data);
                };
                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                if (!process.WaitForExit(timeoutSeconds * 1000))
                {
                    result.TimedOut = true;
                    try { process.Kill(); } catch { }
                }
                else
                {
                    process.WaitForExit();
                    result.ExitCode = process.ExitCode;
                }
                result.StdOut = stdout.ToString();
                result.StdErr = stderr.ToString();
            }
            return result;
        }
    }

    internal static class NetworkManager
    {
        public static NetworkSnapshot Collect(GuardConfig config, out NetworkSnapshot managed)
        {
            List<NetworkSnapshot> snapshots = new List<NetworkSnapshot>();
            Dictionary<string, string> profiles = GetConnectionProfiles();
            List<string> wifiSsids = GetWifiSsids();

            foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                    nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;

                IPInterfaceProperties props;
                try { props = nic.GetIPProperties(); }
                catch { continue; }

                NetworkSnapshot snapshot = new NetworkSnapshot
                {
                    AdapterName = nic.Name,
                    AdapterDescription = nic.Description,
                    AdapterId = nic.Id,
                    IsWireless = nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ||
                                 Regex.IsMatch(nic.Description ?? "", "(?i)wi-?fi|wireless|wlan|无线")
                };

                foreach (UnicastIPAddressInformation address in props.UnicastAddresses)
                {
                    if (address.Address.AddressFamily == AddressFamily.InterNetwork)
                        snapshot.Ipv4Addresses.Add(address.Address.ToString());
                }
                foreach (GatewayIPAddressInformation gateway in props.GatewayAddresses)
                {
                    if (gateway.Address.AddressFamily == AddressFamily.InterNetwork)
                        snapshot.Gateways.Add(gateway.Address.ToString());
                }
                foreach (IPAddress dns in props.DnsAddresses)
                {
                    if (dns.AddressFamily == AddressFamily.InterNetwork)
                        snapshot.DnsServers.Add(dns.ToString());
                }

                string profileName;
                if (profiles.TryGetValue(snapshot.AdapterName, out profileName)) snapshot.ProfileName = profileName;
                if (snapshot.IsWireless && wifiSsids.Count > 0) snapshot.Ssid = wifiSsids[0];
                try
                {
                    IPv4InterfaceProperties ipv4 = props.GetIPv4Properties();
                    snapshot.IsDhcp = ipv4 != null && ipv4.IsDhcpEnabled;
                }
                catch { snapshot.IsDhcp = false; }

                if (snapshot.Ipv4Addresses.Count > 0 || snapshot.Gateways.Count > 0 || !string.IsNullOrEmpty(snapshot.ProfileName))
                    snapshots.Add(snapshot);
            }

            managed = ChooseManagedSnapshot(snapshots, config);
            if (managed != null) return managed;
            return snapshots.FirstOrDefault(delegate(NetworkSnapshot s) { return s.Gateways.Count > 0; }) ??
                   snapshots.FirstOrDefault() ??
                   new NetworkSnapshot { AdapterName = "", AdapterDescription = "", AdapterId = "", ProfileName = "" };
        }

        internal static NetworkSnapshot ChooseManagedSnapshot(
            IEnumerable<NetworkSnapshot> snapshots,
            GuardConfig config)
        {
            return snapshots
                .Where(delegate(NetworkSnapshot s) { return IsManaged(s, config); })
                .OrderByDescending(delegate(NetworkSnapshot s) { return s.HasUsableIp && s.Gateways.Count > 0; })
                .ThenByDescending(delegate(NetworkSnapshot s) { return s.Gateways.Count > 0; })
                .ThenByDescending(delegate(NetworkSnapshot s) { return s.Ipv4Addresses.Count; })
                .FirstOrDefault();
        }

        public static NetworkSnapshot RefreshManaged(GuardConfig config, NetworkSnapshot fallback)
        {
            NetworkSnapshot managed;
            Collect(config, out managed);
            return managed ?? fallback;
        }

        public static bool WaitForUsableIp(string adapterId, int timeoutMilliseconds)
        {
            if (string.IsNullOrWhiteSpace(adapterId)) return false;
            Stopwatch elapsed = Stopwatch.StartNew();
            while (elapsed.ElapsedMilliseconds < timeoutMilliseconds)
            {
                foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up ||
                        !string.Equals(nic.Id, adapterId, StringComparison.OrdinalIgnoreCase)) continue;
                    try
                    {
                        bool hasAddress = false;
                        bool hasGateway = false;
                        IPInterfaceProperties properties = nic.GetIPProperties();
                        foreach (UnicastIPAddressInformation address in properties.UnicastAddresses)
                        {
                            if (address.Address.AddressFamily == AddressFamily.InterNetwork &&
                                !address.Address.ToString().StartsWith("169.254.", StringComparison.Ordinal))
                            {
                                hasAddress = true;
                                break;
                            }
                        }
                        foreach (GatewayIPAddressInformation gateway in properties.GatewayAddresses)
                        {
                            if (gateway.Address.AddressFamily == AddressFamily.InterNetwork)
                            {
                                hasGateway = true;
                                break;
                            }
                        }
                        if (hasAddress && hasGateway) return true;
                    }
                    catch { }
                }
                Thread.Sleep(250);
            }
            return false;
        }

        public static bool IsManaged(NetworkSnapshot snapshot, GuardConfig config)
        {
            if (snapshot == null) return false;
            return MatchesAny(snapshot.ProfileName, config.CampusProfiles) ||
                   MatchesAny(snapshot.Ssid, config.CampusSsids) ||
                   MatchesAny(snapshot.AdapterDescription, config.AdapterPatterns) ||
                   MatchesAny(snapshot.AdapterName, config.AdapterPatterns);
        }

        internal static bool IsCampusWirelessNetwork(GuardConfig config, IEnumerable<string> ssids)
        {
            if (ssids == null) return false;
            foreach (string ssid in ssids)
            {
                if (MatchesAny(ssid, config.CampusProfiles) || MatchesAny(ssid, config.CampusSsids))
                    return true;
            }
            return false;
        }

        private static bool MatchesAny(string value, string[] patterns)
        {
            if (string.IsNullOrEmpty(value) || patterns == null) return false;
            foreach (string pattern in patterns)
            {
                if (string.IsNullOrWhiteSpace(pattern)) continue;
                string regex = "^" + Regex.Escape(pattern.Trim()).Replace("\\*", ".*") + "$";
                if (Regex.IsMatch(value, regex, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return true;
            }
            return false;
        }

        private static Dictionary<string, string> GetConnectionProfiles()
        {
            Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string command =
                "[Console]::OutputEncoding=[System.Text.Encoding]::UTF8;" +
                "Get-NetConnectionProfile | ForEach-Object { $_.InterfaceAlias + [char]9 + $_.Name }";
            ProcessResult process = ProcessRunner.Run(
                "powershell.exe",
                "-NoProfile -NonInteractive -Command \"" + command.Replace("\"", "\\\"") + "\"",
                15);
            foreach (string raw in (process.StdOut ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] parts = raw.Split('\t');
                if (parts.Length >= 2) result[parts[0].Trim()] = parts[1].Trim();
            }
            return result;
        }

        internal static List<string> GetWifiSsids()
        {
            List<string> result = new List<string>();
            ProcessResult process = ProcessRunner.Run("netsh.exe", "wlan show interfaces", 10);
            foreach (string line in (process.StdOut ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                Match match = Regex.Match(line, @"^\s*SSID\s*:\s*(.+?)\s*$", RegexOptions.IgnoreCase);
                if (match.Success && !result.Contains(match.Groups[1].Value)) result.Add(match.Groups[1].Value);
            }
            return result;
        }

        public static bool RenewLease(GuardConfig config, string adapterName, string reason)
        {
            if (string.IsNullOrWhiteSpace(adapterName)) return false;
            Logger.Info("对校园网网卡“" + adapterName + "”执行租约修复：" + reason);
            string quoted = "\"" + adapterName.Replace("\"", "\\\"") + "\"";
            ProcessResult release = ProcessRunner.Run("ipconfig.exe", "/release " + quoted, config.ProcessTimeoutSeconds);
            if (release.TimedOut) Logger.Warn("ipconfig /release 超时");
            Thread.Sleep(800);
            ProcessResult flush = ProcessRunner.Run("ipconfig.exe", "/flushdns", 15);
            if (flush.ExitCode != 0) Logger.Warn("刷新 DNS 缓存失败");
            ProcessResult renew = ProcessRunner.Run("ipconfig.exe", "/renew " + quoted, config.ProcessTimeoutSeconds);
            if (renew.TimedOut || renew.ExitCode != 0) Logger.Warn("ipconfig /renew 未正常完成，将继续检查网络状态");
            Thread.Sleep(1500);
            return !renew.TimedOut && renew.ExitCode == 0;
        }

        public static void FlushDns(GuardConfig config)
        {
            ProcessRunner.Run("ipconfig.exe", "/flushdns", 15);
        }

        public static bool SetDnsToDhcp(GuardConfig config, string adapterName)
        {
            if (string.IsNullOrWhiteSpace(adapterName)) return false;
            Logger.Info("将校园网网卡“" + adapterName + "”的 DNS 恢复为 DHCP 下发配置");
            string quoted = "\"" + adapterName.Replace("\"", "\\\"") + "\"";
            ProcessResult v4 = ProcessRunner.Run(
                "netsh.exe", "interface ipv4 set dnsservers name=" + quoted + " source=dhcp", 20);
            ProcessResult v6 = ProcessRunner.Run(
                "netsh.exe", "interface ipv6 set dnsservers name=" + quoted + " source=dhcp", 20);
            FlushDns(config);
            Thread.Sleep(1200);
            return v4.ExitCode == 0;
        }

        public static bool SetIpv6Binding(GuardConfig config, string adapterName, bool enabled, string reason)
        {
            if (string.IsNullOrWhiteSpace(adapterName)) return false;
            string safeName = adapterName.Replace("'", "''");
            string action = enabled ? "Enable-NetAdapterBinding" : "Disable-NetAdapterBinding";
            string command =
                "[Console]::OutputEncoding=[System.Text.Encoding]::UTF8;" +
                "try{" +
                "$name='" + safeName + "';" +
                "$b=Get-NetAdapterBinding -Name $name -ComponentID ms_tcpip6 -ErrorAction Stop;" +
                "if(-not $b){exit 3};" +
                "$want=" + (enabled ? "$true" : "$false") + ";" +
                "if($b.Enabled -ne $want){" + action +
                " -Name $name -ComponentID ms_tcpip6 -Confirm:$false -ErrorAction Stop | Out-Null;" +
                "Start-Sleep -Milliseconds 600;Write-Output 'CHANGED'}else{Write-Output 'ALREADY'};" +
                "$b=Get-NetAdapterBinding -Name $name -ComponentID ms_tcpip6 -ErrorAction Stop;" +
                "if($b.Enabled -eq $want){exit 0}else{exit 1}" +
                "}catch{exit 4}";
            ProcessResult result = ProcessRunner.Run(
                "powershell.exe",
                "-NoProfile -NonInteractive -Command \"" + command.Replace("\"", "\\\"") + "\"",
                Math.Max(20, config.ProcessTimeoutSeconds));
            if (!result.TimedOut && result.ExitCode == 0)
            {
                bool changed = (result.StdOut ?? "").IndexOf("CHANGED", StringComparison.OrdinalIgnoreCase) >= 0;
                if (changed)
                    Logger.Info((enabled ? "已恢复" : "已禁用") + "校园网网卡“" + adapterName + "”的 IPv6 绑定：" + reason);
                else
                    Logger.Info("网卡“" + adapterName + "”的 IPv6 绑定已处于目标状态（" + (enabled ? "启用" : "禁用") + "）");
                return true;
            }
            Logger.Warn("IPv6 绑定切换未完成（退出码=" + result.ExitCode + "，超时=" + result.TimedOut + "）");
            return false;
        }

        public static bool SetIpv6BindingWithRetries(
            GuardConfig config,
            string adapterName,
            bool enabled,
            string reason,
            int attempts)
        {
            attempts = Math.Max(1, attempts);
            for (int attempt = 1; attempt <= attempts; attempt++)
            {
                string attemptReason = attempt == 1 ? reason : reason + "（重试 " + attempt + "/" + attempts + "）";
                if (SetIpv6Binding(config, adapterName, enabled, attemptReason)) return true;
                if (attempt < attempts) Thread.Sleep(500);
            }
            return false;
        }

        public static bool SetFallbackDns(GuardConfig config, string adapterName)
        {
            if (string.IsNullOrWhiteSpace(adapterName) || config.FallbackDnsServers == null ||
                config.FallbackDnsServers.Length == 0) return false;
            string[] servers = config.FallbackDnsServers.Where(delegate(string s)
            {
                IPAddress ip;
                return IPAddress.TryParse(s, out ip) && ip.AddressFamily == AddressFamily.InterNetwork;
            }).ToArray();
            if (servers.Length == 0) return false;

            Logger.Warn("DHCP DNS 仍不可用，临时设置备用 DNS：" + string.Join("，", servers));
            string quoted = "\"" + adapterName.Replace("\"", "\\\"") + "\"";
            ProcessRunner.Run(
                "netsh.exe",
                "interface ipv4 set dnsservers name=" + quoted + " source=static address=" + servers[0] +
                " register=primary validate=no",
                20);
            for (int i = 1; i < servers.Length; i++)
            {
                ProcessRunner.Run(
                    "netsh.exe",
                    "interface ipv4 add dnsservers name=" + quoted + " address=" + servers[i] +
                    " index=" + (i + 1) + " validate=no",
                    20);
            }
            FlushDns(config);
            Thread.Sleep(1200);
            return true;
        }

        public static bool IsIpOk(GuardConfig config)
        {
            foreach (string host in config.IpProbeHosts)
            {
                if (TcpConnect(host, 443, Math.Min(3000, config.TimeoutSeconds * 1000))) return true;
                if (TcpConnect(host, 80, Math.Min(2500, config.TimeoutSeconds * 1000))) return true;
            }
            return false;
        }

        private static bool TcpConnect(string host, int port, int timeoutMs)
        {
            try
            {
                using (TcpClient client = new TcpClient())
                {
                    IAsyncResult ar = client.BeginConnect(host, port, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(timeoutMs)) return false;
                    client.EndConnect(ar);
                    return true;
                }
            }
            catch { return false; }
        }

        public static bool DnsResolves(string domain, int timeoutMs)
        {
            try
            {
                IAsyncResult ar = Dns.BeginGetHostAddresses(domain, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(timeoutMs)) return false;
                IPAddress[] addresses = Dns.EndGetHostAddresses(ar);
                return addresses != null && addresses.Length > 0;
            }
            catch { return false; }
        }
    }

    internal static class HealthChecker
    {
        public static HealthResult Check(GuardConfig config)
        {
            HealthResult result = new HealthResult();

            bool allDns = config.ProbeDomains.Length > 0;
            StringBuilder dnsParts = new StringBuilder();
            foreach (string domain in config.ProbeDomains)
            {
                bool ok = NetworkManager.DnsResolves(domain, config.TimeoutSeconds * 1000);
                if (dnsParts.Length > 0) dnsParts.Append(",");
                dnsParts.Append(domain).Append("=").Append(ok ? "OK" : "FAIL");
                if (!ok) allDns = false;
            }
            result.DnsOk = allDns;
            result.Details.Append(" DNS[").Append(dnsParts).Append("]");

            bool httpOk = false;
            bool portalHintFound = false;
            foreach (ProbeDefinition probe in config.HttpProbes.OrderBy(delegate(ProbeDefinition p)
            {
                return (p.Url ?? "").IndexOf("msftncsi.com/ncsi.txt", StringComparison.OrdinalIgnoreCase) >= 0 ? 0 : 1;
            }))
            {
                try
                {
                    HttpSession session = new HttpSession(config);
                    HttpFetchResult fetched = session.Fetch(probe.Url, 6, true);
                    string expected = probe.Expected ?? "";
                    if (fetched.StatusCode == 200 && fetched.Body.IndexOf(expected, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        httpOk = true;
                        break;
                    }

                    string portalTarget = PortalClient.ExtractPortalTarget(fetched.Body, fetched.FinalUri, config);
                    if (!string.IsNullOrEmpty(portalTarget))
                    {
                        result.PortalHintUrl = portalTarget;
                        result.Details.Append(" PortalHint=YES");
                        portalHintFound = true;
                    }
                    else if (LooksLikePortal(fetched.FinalUri, fetched.Body))
                    {
                        result.PortalHintUrl = fetched.FinalUri.AbsoluteUri;
                        result.Details.Append(" PortalHint=YES");
                        portalHintFound = true;
                    }
                    if (portalHintFound) break;
                }
                catch (Exception ex)
                {
                    result.Details.Append(" ProbeErr=").Append(ex.GetType().Name);
                }
            }

            bool httpsOk = false;
            if (!httpOk && !portalHintFound)
            {
                foreach (string url in config.HttpsProbeUrls)
                {
                    try
                    {
                        HttpSession session = new HttpSession(config);
                        HttpFetchResult fetched = session.Fetch(url, 4, false);
                        if (fetched.StatusCode >= 200 && fetched.StatusCode < 400)
                        {
                            httpsOk = true;
                            break;
                        }
                    }
                    catch { }
                }
            }

            result.InternetOk = httpOk || httpsOk;
            result.Details.Append(" Internet=").Append(result.InternetOk ? "OK" : "FAIL");
            result.Details.Append(httpOk ? "(HTTP)" : httpsOk ? "(HTTPS)" : "");

            // 已发现校园认证页时无需先做公网 TCP 探测，直接进入认证可以显著缩短恢复时间。
            if (!portalHintFound)
            {
                result.IpOk = result.InternetOk || NetworkManager.IsIpOk(config);
                result.Details.Append(" IP=").Append(result.IpOk ? "OK" : "FAIL");
            }
            else
            {
                result.Details.Append(" IP=SKIP(portal)");
            }
            return result;
        }

        internal static bool LooksLikePortal(Uri uri, string body)
        {
            string url = uri == null ? "" : uri.AbsoluteUri;
            string text = body ?? "";
            return Regex.IsMatch(url, "(?i)eportal|wlanuserip|wlanacip|wlanacname|portal") ||
                   Regex.IsMatch(text, "(?i)AuthInterFace\\.login|passwordEncrypt|login_bch\\.js|eportal|" +
                                       "window\\.location|location\\.(?:href|replace|assign)|http-equiv\\s*=\\s*[\"']?refresh");
        }
    }

    internal static class PortalClient
    {
        public static LoginInfo Discover(GuardConfig config, HealthResult health, HttpSession session)
        {
            List<string> candidates = new List<string>();
            if (!string.IsNullOrWhiteSpace(health.PortalHintUrl)) candidates.Add(health.PortalHintUrl);
            candidates.Add(config.PortalUrl);

            Exception last = null;
            foreach (string candidate in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    string current = candidate;
                    for (int hop = 0; hop < 6; hop++)
                    {
                        Logger.Info("检查认证页面：" + current);
                        HttpFetchResult page = session.Fetch(current, 10, true);
                        Logger.Info("页面响应：HTTP " + page.StatusCode + "，最终地址=" + page.FinalUri.AbsoluteUri +
                                    "，正文长度=" + (page.Body ?? "").Length);
                        if (IsSuccessPage(page))
                        {
                            Logger.Info("认证站显示当前会话已登录");
                            return new LoginInfo { AlreadyAuthenticated = true, PageUrl = page.FinalUri.AbsoluteUri };
                        }
                        if (LooksLikeLoginPage(page.Body))
                        {
                            LoginInfo info = ParseLoginPage(page, config, session);
                            Logger.Info("已识别登录页面；加密=" + (info.PasswordEncrypt ? "RSA" : "否") +
                                        "；账号前缀=" + (info.UseUsernamePrefix ? "启用(长度" + (info.UsernamePrefix ?? "").Length + ")" : "无") +
                                        "；查询参数长度=" + (info.QueryString ?? "").Length);
                            return info;
                        }

                        string next = ExtractPortalTarget(page.Body, page.FinalUri, config);
                        if (string.IsNullOrEmpty(next) || next.Equals(current, StringComparison.OrdinalIgnoreCase)) break;
                        Logger.Info("从页面中解析到下一步认证地址");
                        current = next;
                    }
                }
                catch (Exception ex)
                {
                    last = ex;
                    Logger.Warn("读取认证页面失败：" + ex.Message);
                }
            }
            if (last != null) throw new InvalidOperationException("无法读取认证页面: " + last.Message, last);
            throw new InvalidOperationException("返回页面不是可识别的登录页面");
        }

        private static bool IsSuccessPage(HttpFetchResult page)
        {
            string url = page.FinalUri == null ? "" : page.FinalUri.AbsoluteUri;
            string body = page.Body ?? "";
            return Regex.IsMatch(url, "(?i)redirectortosuccess|success\\.jsp") ||
                   Regex.IsMatch(body, "登录成功|认证成功");
        }

        private static bool LooksLikeLoginPage(string body)
        {
            string html = body ?? "";
            return Regex.IsMatch(
                html,
                "(?i)id\\s*=\\s*[\"'](?:username|pwd|passwordEncrypt|loginLink_div|selectDisname|pwd_tip|username_tip)[\"']|" +
                "login_bch\\.js|AuthInterFace\\.login|net_access_type");
        }

        private static LoginInfo ParseLoginPage(HttpFetchResult page, GuardConfig config, HttpSession session)
        {
            string html = page.Body ?? "";
            string allScripts = html;
            List<string> scriptUrls = new List<string>();
            foreach (Match script in Regex.Matches(html, "(?is)<script[^>]+src\\s*=\\s*[\"']([^\"']+)[\"']"))
            {
                try
                {
                    Uri scriptUri = new Uri(page.FinalUri, WebUtility.HtmlDecode(script.Groups[1].Value));
                    if (!scriptUrls.Contains(scriptUri.AbsoluteUri))
                    {
                        scriptUrls.Add(scriptUri.AbsoluteUri);
                        if (scriptUrls.Count <= 12)
                        {
                            try { allScripts += "\n" + session.Fetch(scriptUri.AbsoluteUri, 2, true).Body; }
                            catch { }
                        }
                    }
                }
                catch { }
            }

            string query = page.FinalUri == null ? "" : page.FinalUri.Query.TrimStart('?');
            if (string.IsNullOrEmpty(query))
            {
                string hiddenQuery = GetInputValue(html, "queryString");
                if (!string.IsNullOrEmpty(hiddenQuery)) query = hiddenQuery;
            }

            bool encrypt = false;
            string encryptValue = GetInputValue(html, "passwordEncrypt");
            if (string.IsNullOrEmpty(encryptValue))
            {
                Match jsEncrypt = Regex.Match(allScripts, @"passwordEncrypt[^""']{0,40}[""'](true|false)[""']", RegexOptions.IgnoreCase);
                if (jsEncrypt.Success) encryptValue = jsEncrypt.Groups[1].Value;
            }
            if (!string.IsNullOrEmpty(encryptValue)) encrypt = encryptValue.Equals("true", StringComparison.OrdinalIgnoreCase);

            string exponent;
            string modulus;
            FindRsaKey(allScripts, out exponent, out modulus);
            if (encrypt && (string.IsNullOrEmpty(exponent) || string.IsNullOrEmpty(modulus)))
            {
                throw new InvalidOperationException("登录页启用了 RSA，但未能识别公钥参数");
            }
            bool useUsernamePrefix;
            string usernamePrefix = DetectUsernamePrefix(html, allScripts, out useUsernamePrefix);
            string effectiveService = ResolveServiceName(config, query, page.FinalUri.AbsoluteUri, session);

            return new LoginInfo
            {
                PageUrl = page.FinalUri.AbsoluteUri,
                QueryString = query,
                PasswordEncrypt = encrypt,
                RsaExponent = exponent,
                RsaModulus = modulus,
                UsernamePrefix = usernamePrefix,
                UseUsernamePrefix = useUsernamePrefix,
                EffectiveService = effectiveService
            };
        }

        internal static string ResolveServiceName(
            GuardConfig config,
            string queryString,
            string pageUrl,
            HttpSession session)
        {
            string configured = (config.Service ?? "").Trim();
            Match numbered = Regex.Match(configured, "^_service_(\\d+)$", RegexOptions.IgnoreCase);
            if (!numbered.Success) return configured;

            int index;
            if (!int.TryParse(numbered.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out index))
                return configured;

            try
            {
                Uri page = new Uri(pageUrl);
                string endpoint = new Uri(
                    page,
                    "InterFace.do?method=getServices&queryString=" +
                    UrlEncoding.EncodeUriComponent(queryString ?? "")).AbsoluteUri;
                HttpFetchResult response = session.PostForm(endpoint, "");
                Dictionary<string, object> root = Json.Deserialize<Dictionary<string, object>>(response.Body ?? "");
                object rawServices;
                if (!root.TryGetValue("services", out rawServices) || rawServices == null)
                    root.TryGetValue("serviceJson", out rawServices);
                string json = rawServices as string;
                if (json == null && rawServices != null) json = Json.Serialize(rawServices);
                if (string.IsNullOrEmpty(json)) return configured;

                List<Dictionary<string, object>> services = Json.Deserialize<List<Dictionary<string, object>>>(json);
                if (index < 0 || index >= services.Count) return configured;
                object value;
                string name = services[index].TryGetValue("serviceName", out value) && value != null
                    ? Convert.ToString(value, CultureInfo.InvariantCulture)
                    : "";
                if (string.IsNullOrWhiteSpace(name)) return configured;
                Logger.Info("认证服务映射：" + configured + " -> " + name);
                return name;
            }
            catch (Exception ex)
            {
                Logger.Warn("读取动态服务列表失败，沿用配置值 " + configured + "：" + ex.Message);
                return configured;
            }
        }

        public static bool AttemptLogin(
            GuardConfig config,
            LoginInfo info,
            HttpSession session,
            out string responseMessage,
            out string responseResult)
        {
            responseMessage = "";
            responseResult = "";
            string password = Vault.Unprotect(config.PasswordProtected);
            string mac = "111111111";
            Match macMatch = Regex.Match(info.QueryString ?? "", "(?i)(?:^|&)mac=([^&]+)");
            if (macMatch.Success) mac = Uri.UnescapeDataString(macMatch.Groups[1].Value);

            string submittedPassword = password;
            if (info.PasswordEncrypt)
            {
                submittedPassword = RsaJsCompat.Encrypt(password + ">" + mac, info.RsaExponent, info.RsaModulus);
            }

            string effectiveUsername = (info.UseUsernamePrefix ? info.UsernamePrefix : "") + config.Username;
            string effectiveService = !string.IsNullOrWhiteSpace(info.EffectiveService)
                ? info.EffectiveService
                : (config.Service ?? "");
            string body =
                "userId=" + UrlEncoding.DoubleEncode(effectiveUsername) +
                "&password=" + UrlEncoding.DoubleEncode(submittedPassword) +
                "&service=" + UrlEncoding.DoubleEncode(effectiveService) +
                "&queryString=" + UrlEncoding.DoubleEncode(info.QueryString ?? "") +
                "&operatorPwd=&operatorUserId=&validcode=" +
                "&passwordEncrypt=" + UrlEncoding.DoubleEncode(info.PasswordEncrypt ? "true" : "false");

            string endpoint = BuildLoginEndpoint(config, info.PageUrl);
            Logger.Info("向认证接口提交登录请求");
            HttpFetchResult response = session.PostForm(endpoint, body);
            if (response.StatusCode < 200 || response.StatusCode >= 300)
                throw new WebException("认证接口返回 HTTP " + response.StatusCode);

            string text = (response.Body ?? "").Trim();
            Dictionary<string, object> json = null;
            try
            {
                json = Json.Deserialize<Dictionary<string, object>>(text);
            }
            catch
            {
                Match resultMatch = Regex.Match(text, "\"result\"\\s*:\\s*\"([^\"]+)\"");
                Match messageMatch = Regex.Match(text, "\"message\"\\s*:\\s*\"([^\"]*)\"");
                if (resultMatch.Success) responseResult = resultMatch.Groups[1].Value;
                if (messageMatch.Success) responseMessage = Regex.Unescape(messageMatch.Groups[1].Value);
            }
            if (json != null)
            {
                object value;
                if (json.TryGetValue("result", out value) && value != null) responseResult = Convert.ToString(value, CultureInfo.InvariantCulture);
                if (json.TryGetValue("message", out value) && value != null) responseMessage = Convert.ToString(value, CultureInfo.InvariantCulture);
            }
            responseMessage = Sanitize(responseMessage, effectiveUsername);
            return responseResult.Equals("success", StringComparison.OrdinalIgnoreCase);
        }

        internal static string ExtractPortalTarget(string body, Uri baseUri, GuardConfig config)
        {
            if (string.IsNullOrEmpty(body)) return "";
            string text = WebUtility.HtmlDecode(body)
                .Replace("\\/", "/")
                .Replace("\\u0026", "&")
                .Replace("\\u0026amp;", "&")
                .Replace("\\x26", "&");

            List<string> matches = new List<string>();
            foreach (Match match in Regex.Matches(
                text,
                "(?is)http-equiv\\s*=\\s*[\"']?refresh[^>]*content\\s*=\\s*[\"'][^\"']*url\\s*=\\s*([^\"';]+)"))
                matches.Add(match.Groups[1].Value);
            foreach (Match match in Regex.Matches(
                text,
                "(?is)content\\s*=\\s*[\"'][^\"']*url\\s*=\\s*([^\"';]+)[^\"']*[\"'][^>]*http-equiv\\s*=\\s*[\"']?refresh"))
                matches.Add(match.Groups[1].Value);
            foreach (Match match in Regex.Matches(
                text,
                "(?is)(?:window\\.)?location(?:\\s*\\.\\s*(?:href|replace|assign))?\\s*(?:=|\\()\\s*[\"']([^\"']+)[\"']"))
                matches.Add(match.Groups[1].Value);
            foreach (Match match in Regex.Matches(
                text,
                "(?is)https?://(?:eportal\\.hhu\\.edu\\.cn|10\\.96\\.0\\.155)(?::\\d+)?/[^\\s\"'<>\\\\]+"))
                matches.Add(match.Value.TrimEnd(')', ';', ',', ']'));
            foreach (Match match in Regex.Matches(
                text,
                "(?is)[\"'](/eportal/[^\"'<>\\s\\\\]+)[\"']"))
                matches.Add(match.Groups[1].Value);

            Uri configuredBase = null;
            Uri.TryCreate(config.PortalUrl, UriKind.Absolute, out configuredBase);
            foreach (string raw in matches)
            {
                string candidate = WebUtility.HtmlDecode(raw ?? "").Trim().Trim('"', '\'');
                if (candidate.Length == 0 || candidate.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase)) continue;
                if (candidate.StartsWith("//", StringComparison.Ordinal))
                    candidate = (baseUri != null ? baseUri.Scheme : "http") + ":" + candidate;

                Uri resolved;
                if (!Uri.TryCreate(baseUri, candidate, out resolved)) continue;
                if (resolved.Scheme != Uri.UriSchemeHttp && resolved.Scheme != Uri.UriSchemeHttps) continue;

                string host = resolved.Host ?? "";
                bool portalHost = Regex.IsMatch(host, "(?i)^(?:eportal\\.hhu\\.edu\\.cn|10\\.96\\.0\\.155)$") ||
                                  (configuredBase != null && host.Equals(configuredBase.Host, StringComparison.OrdinalIgnoreCase));
                if (!portalHost) continue;
                if (Regex.IsMatch(resolved.AbsolutePath, "(?i)\\.(?:js|css|png|jpe?g|gif|ico|svg|woff2?)$")) continue;
                if (resolved.AbsoluteUri.Equals(config.PortalUrl, StringComparison.OrdinalIgnoreCase) &&
                    resolved.Query.Length == 0) continue;
                return resolved.AbsoluteUri;
            }
            return "";
        }

        private static string BuildLoginEndpoint(GuardConfig config, string pageUrl)
        {
            if (!string.IsNullOrWhiteSpace(config.LoginEndpoint)) return config.LoginEndpoint;
            Uri page = new Uri(pageUrl);
            string path = page.AbsolutePath;
            if (path.EndsWith("/", StringComparison.Ordinal)) return new Uri(page, "InterFace.do?method=login").AbsoluteUri;
            int slash = path.LastIndexOf('/');
            string directory = slash >= 0 ? path.Substring(0, slash + 1) : "/";
            return new Uri(page.GetLeftPart(UriPartial.Authority) + directory + "InterFace.do?method=login").AbsoluteUri;
        }

        internal static string GetInputValue(string html, string idOrName)
        {
            foreach (Match tag in Regex.Matches(html, "(?is)<input\\b[^>]*>"))
            {
                string text = tag.Value;
                if (!Regex.IsMatch(text, "(?i)(?:id|name)\\s*=\\s*[\"']" + Regex.Escape(idOrName) + "[\"']")) continue;
                Match value = Regex.Match(text, "(?i)value\\s*=\\s*[\"']([^\"']*)[\"']");
                if (value.Success) return WebUtility.HtmlDecode(value.Groups[1].Value);
            }
            return "";
        }

        internal static string DetectUsernamePrefix(string html, string scripts, out bool usePrefix)
        {
            usePrefix = false;
            string prefix = GetInputValue(html ?? "", "prefixValue");
            if (string.IsNullOrEmpty(prefix))
            {
                Match assignment = Regex.Match(
                    scripts ?? "",
                    "(?is)(?:var\\s+|let\\s+|const\\s+)?(?:window\\.)?prefixValue\\s*=\\s*[\"']([^\"']*)[\"']");
                if (assignment.Success) prefix = assignment.Groups[1].Value;
            }
            if (string.IsNullOrEmpty(prefix)) return "";

            prefix = WebUtility.HtmlDecode(prefix);
            try { prefix = Regex.Unescape(prefix); }
            catch { }

            // 页面脚本只有在 Tj_yes 为可见状态时才执行 prefixValue + username。
            Match toggle = Regex.Match(
                html ?? "",
                "(?is)<[^>]+\\bid\\s*=\\s*[\"']Tj_yes[\"'][^>]*>");
            bool explicitlyHidden = toggle.Success &&
                (Regex.IsMatch(toggle.Value, "(?i)display\\s*:\\s*none") ||
                 Regex.IsMatch(toggle.Value, "(?i)\\bhidden\\b") ||
                 Regex.IsMatch(toggle.Value, "(?i)type\\s*=\\s*[\"']hidden[\"']"));
            usePrefix = !explicitlyHidden;
            return prefix;
        }

        internal static void FindRsaKey(string sources, out string exponent, out string modulus)
        {
            exponent = "";
            modulus = "";
            Match call = Regex.Match(
                sources,
                @"(?:getKeyPair|RSAKeyPair)\s*\(\s*([^,()]+)\s*,\s*[^,()]+?\s*,\s*([^,()]+)\s*\)",
                RegexOptions.IgnoreCase);
            if (call.Success)
            {
                exponent = ResolveJsValue(call.Groups[1].Value, sources);
                modulus = ResolveJsValue(call.Groups[2].Value, sources);
            }

            if (string.IsNullOrEmpty(modulus) || !Regex.IsMatch(modulus, "^[0-9a-fA-F]{32,}$"))
            {
                Match namedModulus = Regex.Match(
                    sources,
                    @"(?i)\b(?:[A-Za-z0-9_]*modulus[A-Za-z0-9_]*)\s*=\s*[""']([0-9a-fA-F]{32,})[""']");
                if (namedModulus.Success) modulus = namedModulus.Groups[1].Value;
            }
            if (string.IsNullOrEmpty(exponent) || !Regex.IsMatch(exponent, "^[0-9a-fA-F]+$"))
            {
                Match namedExponent = Regex.Match(
                    sources,
                    @"(?i)\b(?:[A-Za-z0-9_]*exponent[A-Za-z0-9_]*)\s*=\s*[""']([0-9a-fA-F]+)[""']");
                if (namedExponent.Success) exponent = namedExponent.Groups[1].Value;
            }
            if (string.IsNullOrEmpty(exponent)) exponent = "10001";
            exponent = exponent.Trim();
            modulus = modulus.Trim();
        }

        private static string ResolveJsValue(string token, string sources)
        {
            token = (token ?? "").Trim();
            Match literal = Regex.Match(token, "^[\"']([^\"']*)[\"']$");
            if (literal.Success) return literal.Groups[1].Value;
            if (Regex.IsMatch(token, "^[0-9a-fA-F]+$")) return token;
            if (!Regex.IsMatch(token, "^[A-Za-z_$][A-Za-z0-9_$]*$")) return "";

            string name = Regex.Escape(token);
            Match assignment = Regex.Match(
                sources,
                @"(?i)(?:\bvar\s+|\bconst\s+|\blet\s+|[""']?\b)" + name +
                @"[""']?\s*[=:]\s*[""']([0-9a-fA-F]{1,1024})[""']");
            return assignment.Success ? assignment.Groups[1].Value : "";
        }

        private static string Sanitize(string message, string username)
        {
            if (message == null) return "";
            if (!string.IsNullOrEmpty(username)) message = message.Replace(username, "***");
            message = message.Replace("\r", " ").Replace("\n", " ");
            return message.Length > 300 ? message.Substring(0, 300) : message;
        }
    }

    internal static class RsaJsCompat
    {
        public static string Encrypt(string text, string exponentHex, string modulusHex)
        {
            if (string.IsNullOrEmpty(modulusHex) || !Regex.IsMatch(modulusHex, "^[0-9a-fA-F]+$"))
                throw new ArgumentException("RSA modulus 无效");
            if (string.IsNullOrEmpty(exponentHex) || !Regex.IsMatch(exponentHex, "^[0-9a-fA-F]+$"))
                throw new ArgumentException("RSA exponent 无效");

            byte[] modulusBytes = HexToBytesBigEndian(modulusHex);
            byte[] exponentBytes = HexToBytesBigEndian(exponentHex);
            BigInteger modulus = new BigInteger(ReverseAndTerminate(modulusBytes));
            BigInteger exponent = new BigInteger(ReverseAndTerminate(exponentBytes));

            int jsDigits = (modulusHex.Length + 3) / 4;
            int chunkSize = 2 * Math.Max(1, jsDigits - 1);
            int outputHexWidth = jsDigits * 4;

            // 网页脚本把相邻两个 charCode 的低字节拼成一个 16 位分块；学号/密码为 ASCII 时等价于直接取字节。
            List<byte> input = new List<byte>(text.Length);
            foreach (char c in text) input.Add((byte)(c & 0xFF));
            while (input.Count % chunkSize != 0) input.Add(0);

            StringBuilder encrypted = new StringBuilder();
            for (int offset = 0; offset < input.Count; offset += chunkSize)
            {
                byte[] block = new byte[chunkSize + 1];
                input.CopyTo(offset, block, 0, chunkSize);
                BigInteger value = new BigInteger(block);
                BigInteger cipher = BigInteger.ModPow(value, exponent, modulus);
                string hex = cipher.ToString("x", CultureInfo.InvariantCulture);
                // .NET Framework 的十六进制格式会额外加一个符号位 0，而网页 BigInt 不包含它。
                hex = hex.TrimStart('0');
                if (hex.Length == 0) hex = "0";
                if (hex.Length < outputHexWidth) hex = hex.PadLeft(outputHexWidth, '0');
                if (encrypted.Length > 0) encrypted.Append(' ');
                encrypted.Append(hex);
            }
            return encrypted.ToString();
        }

        private static byte[] HexToBytesBigEndian(string hex)
        {
            if (hex.Length % 2 != 0) hex = "0" + hex;
            byte[] bytes = new byte[hex.Length / 2];
            for (int i = 0; i < bytes.Length; i++)
                bytes[i] = byte.Parse(hex.Substring(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return bytes;
        }

        private static byte[] ReverseAndTerminate(byte[] bigEndian)
        {
            byte[] result = new byte[bigEndian.Length + 1];
            for (int i = 0; i < bigEndian.Length; i++) result[i] = bigEndian[bigEndian.Length - 1 - i];
            result[result.Length - 1] = 0;
            return result;
        }
    }

    internal static class GuardEngine
    {
        public static int RunOnce(GuardConfig config, bool quiet, bool diagnosisOnly, bool force)
        {
            if (!File.Exists(Paths.ConfigFile))
            {
                Logger.Error("尚未配置。请先运行 CampusNetGuard.exe setup");
                return 2;
            }

            config.Normalize();
            RuntimeState state = LoadState();
            bool stateFileExisted = File.Exists(Paths.StateFile);
            if (!diagnosisOnly && stateFileExisted && state.OnCampus)
            {
                TryFastPortalLogin(config, state, false);
            }
            NetworkSnapshot managed;
            NetworkSnapshot snapshot = NetworkManager.Collect(config, out managed);
            if (managed == null)
            {
                string keptId = null;
                string keptName = null;
                string keptDnsId = null;
                string keptDnsName = null;
                string keptPending = state.PendingIpv6RestoreAdapterName;
                if (!diagnosisOnly && !string.IsNullOrWhiteSpace(state.DnsManagedAdapterName))
                {
                    if (NetworkManager.SetDnsToDhcp(config, state.DnsManagedAdapterName))
                    {
                        keptDnsId = null;
                        keptDnsName = null;
                    }
                    else
                    {
                        keptDnsId = state.DnsManagedAdapterId;
                        keptDnsName = state.DnsManagedAdapterName;
                    }
                }
                if (!diagnosisOnly && !string.IsNullOrWhiteSpace(state.DisabledIpv6AdapterName))
                {
                    if (NetworkManager.SetIpv6Binding(
                        config, state.DisabledIpv6AdapterName, true, "已离开校园网，恢复其他网络的 IPv6"))
                    {
                        keptId = null;
                        keptName = null;
                    }
                    else
                    {
                        keptId = state.DisabledIpv6AdapterId;
                        keptName = state.DisabledIpv6AdapterName;
                    }
                }
                if (!diagnosisOnly && !string.IsNullOrWhiteSpace(state.PendingIpv6RestoreAdapterName))
                {
                    if (string.Equals(state.PendingIpv6RestoreAdapterName, keptName, StringComparison.OrdinalIgnoreCase))
                    {
                        keptPending = null;
                    }
                    else if (NetworkManager.SetIpv6BindingWithRetries(
                        config, state.PendingIpv6RestoreAdapterName, true, "已离开校园网，补恢复待恢复网卡的 IPv6", 3))
                    {
                        keptPending = null;
                    }
                }
                Logger.Info("当前网络不属于受管理校园网（适配器=" + (snapshot.AdapterName ?? "") +
                            "，配置文件=" + (snapshot.ProfileName ?? "") + "，SSID=" + (snapshot.Ssid ?? "") +
                            "），不执行校园网认证或租约操作");
                if (!diagnosisOnly) SaveState(new RuntimeState
                {
                    OnCampus = false,
                    NetworkKey = snapshot.Key,
                    LastRunUtc = DateTime.UtcNow,
                    LastResult = "not-campus",
                    DisabledIpv6AdapterId = keptId,
                    DisabledIpv6AdapterName = keptName,
                    PendingIpv6RestoreAdapterName = keptPending,
                    DnsManagedAdapterId = keptDnsId,
                    DnsManagedAdapterName = keptDnsName
                });
                return 0;
            }
            snapshot = managed;

            Logger.Info("识别为校园网：适配器=" + snapshot.AdapterName + "，配置文件=" + (snapshot.ProfileName ?? "") +
                        "，SSID=" + (snapshot.Ssid ?? "") + "，IPv4=" + string.Join(",", snapshot.Ipv4Addresses.ToArray()) +
                        "，DNS=" + string.Join(",", snapshot.DnsServers.ToArray()));

            if (!diagnosisOnly && !snapshot.HasUsableIp &&
                NetworkManager.WaitForUsableIp(snapshot.AdapterId, 5000))
            {
                snapshot = NetworkManager.RefreshManaged(config, snapshot);
                if (state.OnCampus) TryFastPortalLogin(config, state, false);
            }

            if (!diagnosisOnly)
            {
                if (!string.IsNullOrWhiteSpace(state.PendingIpv6RestoreAdapterName) &&
                    NetworkManager.SetIpv6BindingWithRetries(
                        config, state.PendingIpv6RestoreAdapterName, true, "补恢复之前未成功的旧网卡 IPv6", 3))
                {
                    state.PendingIpv6RestoreAdapterName = null;
                }
                if (!string.IsNullOrWhiteSpace(state.DnsManagedAdapterName) &&
                    !string.Equals(state.DnsManagedAdapterName, snapshot.AdapterName, StringComparison.OrdinalIgnoreCase))
                {
                    if (NetworkManager.SetDnsToDhcp(config, state.DnsManagedAdapterName))
                    {
                        state.DnsManagedAdapterId = null;
                        state.DnsManagedAdapterName = null;
                    }
                }
                if (!string.IsNullOrWhiteSpace(state.DisabledIpv6AdapterName) &&
                    !string.Equals(state.DisabledIpv6AdapterName, snapshot.AdapterName, StringComparison.OrdinalIgnoreCase))
                {
                    if (NetworkManager.SetIpv6Binding(
                        config, state.DisabledIpv6AdapterName, true, "校园网网卡已变化，先恢复旧网卡的 IPv6"))
                    {
                        state.DisabledIpv6AdapterId = null;
                        state.DisabledIpv6AdapterName = null;
                    }
                    else
                    {
                        state.PendingIpv6RestoreAdapterName = state.DisabledIpv6AdapterName;
                        state.DisabledIpv6AdapterId = null;
                        state.DisabledIpv6AdapterName = null;
                    }
                }

                if (config.DisableIpv6OnCampus)
                {
                    bool alreadyDisabled =
                        string.Equals(state.DisabledIpv6AdapterName, snapshot.AdapterName, StringComparison.OrdinalIgnoreCase) &&
                        (string.IsNullOrWhiteSpace(state.DisabledIpv6AdapterId) ||
                         string.Equals(state.DisabledIpv6AdapterId, snapshot.AdapterId, StringComparison.OrdinalIgnoreCase));
                    if (!alreadyDisabled &&
                        NetworkManager.SetIpv6Binding(
                            config, snapshot.AdapterName, false, "避免交易软件优先访问不可用的校园网 IPv6"))
                    {
                        state.DisabledIpv6AdapterId = snapshot.AdapterId;
                        state.DisabledIpv6AdapterName = snapshot.AdapterName;
                    }
                }
                else if (!string.IsNullOrWhiteSpace(state.DisabledIpv6AdapterName))
                {
                    if (NetworkManager.SetIpv6Binding(
                        config, state.DisabledIpv6AdapterName, true, "配置已关闭校园网 IPv6 自动管理"))
                    {
                        state.DisabledIpv6AdapterId = null;
                        state.DisabledIpv6AdapterName = null;
                    }
                }
            }

            bool lastRunFailed = string.Equals(state.LastResult, "login-failed", StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(state.LastResult, "auth-ok-network-unhealthy", StringComparison.OrdinalIgnoreCase);
            bool recentFailure = stateFileExisted && state.OnCampus && !force &&
                                 string.Equals(state.NetworkKey, snapshot.Key, StringComparison.OrdinalIgnoreCase) &&
                                 state.LastRunUtc.Year > 2000 &&
                                 (DateTime.UtcNow - state.LastRunUtc).TotalSeconds >= 0 &&
                                 (DateTime.UtcNow - state.LastRunUtc).TotalSeconds < 120 &&
                                 lastRunFailed;
            if (recentFailure)
            {
                Logger.Info("距上次失败尝试不足 2 分钟，忽略由续租重连触发的重复网络事件");
                if (!diagnosisOnly) SaveState(state);
                return 0;
            }
            bool renewed = false;

            if (!diagnosisOnly && !snapshot.HasUsableIp)
            {
                renewed = NetworkManager.RenewLease(config, snapshot.AdapterName, "IPv4 地址无效或尚未取得");
            }

            if (renewed) snapshot = NetworkManager.RefreshManaged(config, snapshot);

            HealthResult health = HealthChecker.Check(config);
            Logger.Info("网络初检：" + health.Details);
            if (health.Healthy)
            {
                SaveState(new RuntimeState
                {
                    OnCampus = true,
                    NetworkKey = snapshot.Key,
                    LastRunUtc = DateTime.UtcNow,
                    LastSuccessUtc = DateTime.UtcNow,
                    LastResult = "healthy",
                    DisabledIpv6AdapterId = state.DisabledIpv6AdapterId,
                    DisabledIpv6AdapterName = state.DisabledIpv6AdapterName,
                    PendingIpv6RestoreAdapterName = state.PendingIpv6RestoreAdapterName,
                    DnsManagedAdapterId = state.DnsManagedAdapterId,
                    DnsManagedAdapterName = state.DnsManagedAdapterName
                });
                return 0;
            }
            if (diagnosisOnly) return 1;

            if (!health.DnsOk)
            {
                Logger.Warn("DNS 解析检查未通过，开始刷新缓存并重新取得 DHCP 配置");
                if (!renewed)
                {
                    renewed = NetworkManager.RenewLease(config, snapshot.AdapterName, "DNS 解析失败，刷新租约与 DHCP 下发的 DNS");
                }
                else
                {
                    NetworkManager.FlushDns(config);
                }
                Thread.Sleep(1500);
                snapshot = NetworkManager.RefreshManaged(config, snapshot);
                health = HealthChecker.Check(config);
                Logger.Info("续租后检查：" + health.Details);

                if (!health.DnsOk && config.ResetDnsToDhcpOnFailure)
                {
                    if (NetworkManager.SetDnsToDhcp(config, snapshot.AdapterName))
                    {
                        state.DnsManagedAdapterId = snapshot.AdapterId;
                        state.DnsManagedAdapterName = snapshot.AdapterName;
                    }
                    Thread.Sleep(1200);
                    snapshot = NetworkManager.RefreshManaged(config, snapshot);
                    health = HealthChecker.Check(config);
                    Logger.Info("DNS 恢复 DHCP 后检查：" + health.Details);
                }
            }

            if (health.Healthy)
            {
                SaveState(new RuntimeState
                {
                    OnCampus = true,
                    NetworkKey = snapshot.Key,
                    LastRunUtc = DateTime.UtcNow,
                    LastSuccessUtc = DateTime.UtcNow,
                    LastResult = "healthy-after-dns-repair",
                    DisabledIpv6AdapterId = state.DisabledIpv6AdapterId,
                    DisabledIpv6AdapterName = state.DisabledIpv6AdapterName,
                    PendingIpv6RestoreAdapterName = state.PendingIpv6RestoreAdapterName,
                    DnsManagedAdapterId = state.DnsManagedAdapterId,
                    DnsManagedAdapterName = state.DnsManagedAdapterName
                });
                return 0;
            }

            if (!renewed && string.IsNullOrEmpty(health.PortalHintUrl))
            {
                renewed = NetworkManager.RenewLease(config, snapshot.AdapterName, "未发现有效认证跳转，排除旧租约影响");
                if (renewed)
                {
                    snapshot = NetworkManager.RefreshManaged(config, snapshot);
                    health = HealthChecker.Check(config);
                    Logger.Info("租约刷新后检查：" + health.Details);
                    if (health.Healthy)
                    {
                        SaveState(new RuntimeState
                        {
                            OnCampus = true,
                            NetworkKey = snapshot.Key,
                            LastRunUtc = DateTime.UtcNow,
                            LastSuccessUtc = DateTime.UtcNow,
                            LastResult = "healthy-after-lease-repair",
                            DisabledIpv6AdapterId = state.DisabledIpv6AdapterId,
                            DisabledIpv6AdapterName = state.DisabledIpv6AdapterName,
                            PendingIpv6RestoreAdapterName = state.PendingIpv6RestoreAdapterName,
                            DnsManagedAdapterId = state.DnsManagedAdapterId,
                            DnsManagedAdapterName = state.DnsManagedAdapterName
                        });
                        return 0;
                    }
                }
            }

            string lastResult = "login-failed";
            string lastMessage = "";
            bool loginSuccess = false;
            HttpSession session = new HttpSession(config);
            try
            {
                LoginInfo loginInfo = PortalClient.Discover(config, health, session);
                if (loginInfo.AlreadyAuthenticated)
                {
                    loginSuccess = true;
                    lastResult = "portal-already-authenticated";
                }
                else
                {
                    int attempts = Math.Max(1, config.MaxPortalRetries);
                    for (int attempt = 1; attempt <= attempts; attempt++)
                    {
                        try
                        {
                            string message;
                            string resultCode;
                            loginSuccess = PortalClient.AttemptLogin(config, loginInfo, session, out message, out resultCode);
                            lastMessage = message;
                            Logger.Info("认证尝试 " + attempt + "/" + attempts + "：result=" +
                                        (resultCode ?? "(empty)") + (string.IsNullOrEmpty(message) ? "" : "，message=" + message));
                            if (loginSuccess) break;
                            if (Regex.IsMatch(message ?? "", "密码|password|账号|用户不存在|密码错误", RegexOptions.IgnoreCase))
                                break;
                        }
                        catch (Exception ex)
                        {
                            lastMessage = ex.Message;
                            Logger.Warn("认证尝试 " + attempt + "/" + attempts + " 异常：" + ex.Message);
                        }
                        if (attempt < attempts) Thread.Sleep(2000);
                    }
                }
            }
            catch (Exception ex)
            {
                lastMessage = ex.Message;
                Logger.Warn("认证流程失败：" + ex.Message);
            }

            if (loginSuccess)
            {
                Thread.Sleep(700);
                NetworkManager.FlushDns(config);
                snapshot = NetworkManager.RefreshManaged(config, snapshot);
                health = HealthChecker.Check(config);
                Logger.Info("认证后检查：" + health.Details);

                if (!health.DnsOk && config.ResetDnsToDhcpOnFailure)
                {
                    if (NetworkManager.SetDnsToDhcp(config, snapshot.AdapterName))
                    {
                        state.DnsManagedAdapterId = snapshot.AdapterId;
                        state.DnsManagedAdapterName = snapshot.AdapterName;
                    }
                    Thread.Sleep(1200);
                    snapshot = NetworkManager.RefreshManaged(config, snapshot);
                    health = HealthChecker.Check(config);
                    Logger.Info("认证后 DNS 恢复检查：" + health.Details);
                }
                if (!health.DnsOk)
                {
                    if (NetworkManager.SetFallbackDns(config, snapshot.AdapterName))
                    {
                        state.DnsManagedAdapterId = snapshot.AdapterId;
                        state.DnsManagedAdapterName = snapshot.AdapterName;
                    }
                    Thread.Sleep(1200);
                    snapshot = NetworkManager.RefreshManaged(config, snapshot);
                    health = HealthChecker.Check(config);
                    Logger.Info("备用 DNS 检查：" + health.Details);
                }

                if (health.Healthy)
                {
                    lastResult = "success";
                }
                else
                {
                    lastResult = "auth-ok-network-unhealthy";
                    Logger.Warn("认证成功，但联网或 DNS 仍未恢复");
                }
            }

            SaveState(new RuntimeState
            {
                OnCampus = true,
                NetworkKey = snapshot.Key,
                LastRunUtc = DateTime.UtcNow,
                LastSuccessUtc = string.Equals(lastResult, "success", StringComparison.OrdinalIgnoreCase)
                    ? DateTime.UtcNow
                    : state.LastSuccessUtc,
                LastAttemptUtc = DateTime.UtcNow,
                LastResult = lastResult,
                DisabledIpv6AdapterId = state.DisabledIpv6AdapterId,
                DisabledIpv6AdapterName = state.DisabledIpv6AdapterName,
                PendingIpv6RestoreAdapterName = state.PendingIpv6RestoreAdapterName,
                DnsManagedAdapterId = state.DnsManagedAdapterId,
                DnsManagedAdapterName = state.DnsManagedAdapterName
            });
            return lastResult == "success" ? 0 : 1;
        }

        internal static bool TryFastPortalLogin(GuardConfig config, RuntimeState state, bool waitForWirelessIp)
        {
            string adapterId = (state.NetworkKey ?? "").Split('|')[0];
            bool wiredAdapterMatches = false;
            bool wirelessAdapterMatches = false;
            bool hasActiveWireless = false;
            string activeAdapterName = null;
            string activeAdapterId = null;
            bool activeHasGateway = false;
            string wirelessCandidateName = null;
            string wirelessCandidateId = null;
            foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up ||
                    nic.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                    nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                bool hasGateway = false;
                try
                {
                    foreach (GatewayIPAddressInformation gateway in nic.GetIPProperties().GatewayAddresses)
                    {
                        if (gateway.Address.AddressFamily == AddressFamily.InterNetwork)
                        {
                            hasGateway = true;
                            break;
                        }
                    }
                }
                catch { }
                bool wireless = nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ||
                                Regex.IsMatch(nic.Description ?? "", "(?i)wi-?fi|wireless|wlan|无线");
                if (wireless)
                {
                    hasActiveWireless = true;
                    if (string.IsNullOrEmpty(wirelessCandidateName))
                    {
                        wirelessCandidateName = nic.Name;
                        wirelessCandidateId = nic.Id;
                    }
                }
                if (!hasGateway && !wireless) continue;
                if (!string.Equals(nic.Id, adapterId, StringComparison.OrdinalIgnoreCase)) continue;
                if (wireless)
                {
                    wirelessAdapterMatches = true;
                    activeAdapterName = nic.Name;
                    activeAdapterId = nic.Id;
                    activeHasGateway = hasGateway;
                }
                else if (hasGateway)
                {
                    wiredAdapterMatches = true;
                    activeAdapterName = nic.Name;
                    activeAdapterId = nic.Id;
                    activeHasGateway = true;
                }
            }

            bool eligible = wiredAdapterMatches;
            if (!eligible && hasActiveWireless)
            {
                List<string> ssids = NetworkManager.GetWifiSsids();
                bool campusSsid = NetworkManager.IsCampusWirelessNetwork(config, ssids);
                eligible = campusSsid || (wirelessAdapterMatches && ssids.Count == 0);
                if (eligible)
                {
                    activeAdapterName = wirelessCandidateName;
                    activeAdapterId = wirelessCandidateId;
                    activeHasGateway = false;
                }
            }
            if (!eligible || string.IsNullOrWhiteSpace(activeAdapterName)) return false;
            if (!activeHasGateway)
            {
                if (!waitForWirelessIp) return false;
                if (!NetworkManager.WaitForUsableIp(activeAdapterId, 6000)) return false;
            }

            string oldIpv6Adapter = state.DisabledIpv6AdapterName;
            string oldDnsAdapter = state.DnsManagedAdapterName;
            bool disableAttempted = config.DisableIpv6OnCampus &&
                                    !string.Equals(oldIpv6Adapter, activeAdapterName, StringComparison.OrdinalIgnoreCase);
            bool restoreIpv6Attempted = !string.IsNullOrWhiteSpace(oldIpv6Adapter) &&
                                        !string.Equals(oldIpv6Adapter, activeAdapterName, StringComparison.OrdinalIgnoreCase);
            bool restoreDnsAttempted = !string.IsNullOrWhiteSpace(oldDnsAdapter) &&
                                       !string.Equals(oldDnsAdapter, activeAdapterName, StringComparison.OrdinalIgnoreCase);
            bool disableOk = !disableAttempted;
            bool restoreIpv6Ok = !restoreIpv6Attempted;
            bool restoreDnsOk = !restoreDnsAttempted;

            Task networkTask = null;
            if (disableAttempted || restoreIpv6Attempted || restoreDnsAttempted)
            {
                networkTask = Task.Run(delegate
                {
                    // 先禁用当前新校园网网卡 IPv6 保证正在使用的链路，再恢复旧网卡 IPv6。
                    if (disableAttempted)
                    {
                        disableOk = NetworkManager.SetIpv6Binding(
                            config, activeAdapterName, false, "并发快速认证时先禁用新校园网网卡的 IPv6");
                    }
                    if (restoreIpv6Attempted)
                    {
                        restoreIpv6Ok = NetworkManager.SetIpv6BindingWithRetries(
                            config, oldIpv6Adapter, true, "并发快速认证时同步恢复旧校园网网卡的 IPv6", 8);
                    }
                    if (restoreDnsAttempted)
                    {
                        restoreDnsOk = NetworkManager.SetDnsToDhcp(config, oldDnsAdapter);
                    }
                });
            }

            int originalTimeout = config.TimeoutSeconds;
            try
            {
                config.TimeoutSeconds = Math.Min(3, originalTimeout);
                HttpSession session = new HttpSession(config);
                Logger.Info("快速唤醒认证：检查校园门户会话状态");
                HttpFetchResult portalProbe = session.Fetch(config.PortalUrl, 10, false);
                string finalUrl = portalProbe.FinalUri == null ? "" : portalProbe.FinalUri.AbsoluteUri;
                if (Regex.IsMatch(finalUrl, "(?i)success\\.jsp|redirectortosuccess"))
                {
                    Logger.Info("快速唤醒认证：校园会话仍然有效");
                    return true;
                }
                Logger.Info("快速唤醒认证：校园会话已失效，立即登录");
                HealthResult hint = new HealthResult { PortalHintUrl = finalUrl, DnsOk = true };
                LoginInfo loginInfo = PortalClient.Discover(config, hint, session);
                if (loginInfo.AlreadyAuthenticated) return true;

                string message;
                string resultCode;
                bool success = PortalClient.AttemptLogin(config, loginInfo, session, out message, out resultCode);
                Logger.Info("快速唤醒认证：" + (success ? "成功" : "失败") + "，result=" +
                            (resultCode ?? "(empty)") + (string.IsNullOrEmpty(message) ? "" : "，message=" + message));
            }
            catch (Exception ex)
            {
                Logger.Warn("快速认证未完成，转入完整检查：" + ex.Message);
            }
            finally
            {
                config.TimeoutSeconds = originalTimeout;
                bool completed = networkTask == null || networkTask.Wait(20000);
                if (!completed)
                {
                    Logger.Warn("IPv6 并发切换超过 20 秒，将由后续完整检查继续处理");
                }
                else
                {
                    if (restoreIpv6Attempted)
                    {
                        if (restoreIpv6Ok)
                        {
                            if (string.Equals(state.DisabledIpv6AdapterName, oldIpv6Adapter, StringComparison.OrdinalIgnoreCase))
                            {
                                state.DisabledIpv6AdapterId = null;
                                state.DisabledIpv6AdapterName = null;
                            }
                            if (string.Equals(state.PendingIpv6RestoreAdapterName, oldIpv6Adapter, StringComparison.OrdinalIgnoreCase))
                                state.PendingIpv6RestoreAdapterName = null;
                        }
                        else
                        {
                            state.PendingIpv6RestoreAdapterName = oldIpv6Adapter;
                        }
                    }
                    if (disableAttempted && disableOk)
                    {
                        NetworkInterface active = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(
                            delegate(NetworkInterface n)
                            {
                                return string.Equals(n.Name, activeAdapterName, StringComparison.OrdinalIgnoreCase);
                            });
                        state.DisabledIpv6AdapterId = active == null ? null : active.Id;
                        state.DisabledIpv6AdapterName = activeAdapterName;
                    }
                    if (restoreDnsOk && restoreDnsAttempted)
                    {
                        state.DnsManagedAdapterId = null;
                        state.DnsManagedAdapterName = null;
                    }
                    SaveState(state);
                }
            }
            return true;
        }

        internal static RuntimeState LoadState()
        {
            try
            {
                if (File.Exists(Paths.StateFile)) return Json.Deserialize<RuntimeState>(File.ReadAllText(Paths.StateFile, Encoding.UTF8));
            }
            catch { }
            return new RuntimeState();
        }

        private static void SaveState(RuntimeState state)
        {
            try
            {
                Directory.CreateDirectory(Paths.DataDir);
                string temp = Paths.StateFile + ".tmp";
                File.WriteAllText(temp, Json.Serialize(state), new UTF8Encoding(false));
                if (File.Exists(Paths.StateFile)) File.Replace(temp, Paths.StateFile, null);
                else File.Move(temp, Paths.StateFile);
            }
            catch (Exception ex)
            {
                Logger.Warn("保存运行状态失败：" + ex.Message);
            }
        }
    }

    internal static class KeepAliveEngine
    {
        public static int Run(GuardConfig config, bool quiet)
        {
            config.Normalize();
            RuntimeState state;
            try
            {
                if (!File.Exists(Paths.StateFile)) return 0;
                state = Json.Deserialize<RuntimeState>(File.ReadAllText(Paths.StateFile, Encoding.UTF8));
            }
            catch
            {
                return 0;
            }

            if (state == null || !state.OnCampus || string.IsNullOrWhiteSpace(state.NetworkKey)) return 0;
            string adapterId = state.NetworkKey.Split('|')[0];
            NetworkInterface active = null;
            foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up ||
                    nic.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                    nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                if (string.Equals(nic.Id, adapterId, StringComparison.OrdinalIgnoreCase))
                {
                    active = nic;
                    break;
                }
            }
            if (active == null) return 0;

            bool usable = false;
            bool hasGateway = false;
            try
            {
                IPInterfaceProperties properties = active.GetIPProperties();
                foreach (UnicastIPAddressInformation address in properties.UnicastAddresses)
                {
                    if (address.Address.AddressFamily == AddressFamily.InterNetwork &&
                        !address.Address.ToString().StartsWith("169.254.", StringComparison.Ordinal))
                    {
                        usable = true;
                        break;
                    }
                }
                foreach (GatewayIPAddressInformation gateway in properties.GatewayAddresses)
                {
                    if (gateway.Address.AddressFamily == AddressFamily.InterNetwork)
                    {
                        hasGateway = true;
                        break;
                    }
                }
            }
            catch { }
            if (!usable || !hasGateway) return GuardEngine.RunOnce(config, quiet, false, false);

            int originalTimeout = config.TimeoutSeconds;
            try
            {
                config.TimeoutSeconds = 2;
                HttpSession session = new HttpSession(config);
                try
                {
                    HttpFetchResult ncsi = session.Fetch("http://www.msftncsi.com/ncsi.txt", 6, true);
                    if (ncsi.StatusCode == 200 &&
                        (ncsi.Body ?? "").IndexOf("Microsoft NCSI", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return 0;
                    }
                    string portal = PortalClient.ExtractPortalTarget(ncsi.Body, ncsi.FinalUri, config);
                    if (!string.IsNullOrEmpty(portal))
                        return GuardEngine.RunOnce(config, quiet, false, false);
                }
                catch { }

                try
                {
                    HttpFetchResult fallback = session.Fetch("https://www.baidu.com/", 4, false);
                    if (fallback.StatusCode >= 200 && fallback.StatusCode < 400) return 0;
                }
                catch { }
                return GuardEngine.RunOnce(config, quiet, false, false);
            }
            finally
            {
                config.TimeoutSeconds = originalTimeout;
            }
        }
    }

    internal static class NetworkStatusBoost
    {
        private const string InternetKey =
            @"SYSTEM\CurrentControlSet\Services\NlaSvc\Parameters\Internet";

        public static int Begin()
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(InternetKey, true))
                {
                    if (key == null) return -1;
                    object probing = key.GetValue("EnableActiveProbing");
                    if (probing == null || Convert.ToInt32(probing, CultureInfo.InvariantCulture) != 0) return -1;
                    object current = key.GetValue("PassivePollPeriod");
                    int original = current == null ? 15 : Convert.ToInt32(current, CultureInfo.InvariantCulture);
                    key.SetValue("PassivePollPeriod", 1, RegistryValueKind.DWord);
                    return original;
                }
            }
            catch { return -1; }
        }

        public static void End(int originalPeriod)
        {
            if (originalPeriod < 0) return;
            try
            {
                Thread.Sleep(1200);
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(InternetKey, true))
                {
                    if (key != null) key.SetValue("PassivePollPeriod", originalPeriod, RegistryValueKind.DWord);
                }
            }
            catch { }
        }
    }

    internal static class Program
    {
        private static int Main(string[] args)
        {
            try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
            string command = args.Length > 0 ? args[0].ToLowerInvariant() : "help";
            bool quiet = args.Any(delegate(string a) { return a.Equals("--quiet", StringComparison.OrdinalIgnoreCase); });
            Logger.Initialize(quiet);

            try
            {
                if (command == "version" || command == "--version")
                {
                    Console.WriteLine("CampusNetGuard 1.0.0");
                    return 0;
                }
                if (command == "selftest") return RunSelfTest();
                if (command == "setup") return Setup(args);
                if (command == "status" || command == "diagnose")
                {
                    GuardConfig config = LoadConfigOrDefault();
                    NetworkSnapshot managed;
                    NetworkSnapshot snapshot = NetworkManager.Collect(config, out managed);
                    Console.WriteLine("适配器: " + snapshot.AdapterName);
                    Console.WriteLine("描述: " + snapshot.AdapterDescription);
                    Console.WriteLine("网络配置文件: " + snapshot.ProfileName);
                    Console.WriteLine("SSID: " + snapshot.Ssid);
                    Console.WriteLine("IPv4: " + string.Join(", ", snapshot.Ipv4Addresses));
                    Console.WriteLine("网关: " + string.Join(", ", snapshot.Gateways));
                    Console.WriteLine("DNS: " + string.Join(", ", snapshot.DnsServers));
                    Console.WriteLine("属于受管理校园网: " + (managed != null ? "是" : "否"));
                    HealthResult health = HealthChecker.Check(config);
                    Console.WriteLine("联网检测: " + (health.InternetOk ? "正常" : "异常"));
                    Console.WriteLine("IP 连通性: " + (health.IpOk ? "正常" : "异常"));
                    Console.WriteLine("DNS 解析: " + (health.DnsOk ? "正常" : "异常"));
                    Console.WriteLine("详情: " + health.Details);
                    Console.WriteLine("配置文件存在: " + File.Exists(Paths.ConfigFile));
                    return command == "diagnose" && !health.Healthy ? 1 : 0;
                }
                if (command == "run" || command == "once" || command == "keepalive" || command == "early-auth")
                {
                    return RunExclusive(delegate
                    {
                        GuardConfig config = LoadConfigOrDefault();
                        if (command == "keepalive") return KeepAliveEngine.Run(config, quiet);
                        if (command == "early-auth")
                        {
                            RuntimeState state = GuardEngine.LoadState();
                            if (!state.OnCampus) return 0;
                            GuardEngine.TryFastPortalLogin(config, state, true);
                            return 0;
                        }
                        bool force = args.Any(delegate(string a) { return a.Equals("--force", StringComparison.OrdinalIgnoreCase); });
                        return GuardEngine.RunOnce(config, quiet, false, force);
                    },
                    command == "run" || command == "once" ? 40000 : 0,
                    command != "keepalive");
                }
                if (command == "reset-network")
                {
                    GuardConfig config = LoadConfigOrDefault();
                    NetworkSnapshot managed;
                    NetworkSnapshot snapshot = NetworkManager.Collect(config, out managed);
                    if (managed == null)
                    {
                        Console.Error.WriteLine("当前不是受管理的校园网，拒绝修改租约或 DNS。");
                        return 2;
                    }
                    NetworkManager.RenewLease(config, snapshot.AdapterName, "手动重置");
                    NetworkManager.SetDnsToDhcp(config, snapshot.AdapterName);
                    return 0;
                }
                PrintHelp();
                return 0;
            }
            catch (Exception ex)
            {
                Logger.Error(ex.Message);
                return 1;
            }
        }

        private static GuardConfig LoadConfigOrDefault()
        {
            if (!File.Exists(Paths.ConfigFile)) return new GuardConfig();
            GuardConfig config = Json.Deserialize<GuardConfig>(File.ReadAllText(Paths.ConfigFile, Encoding.UTF8));
            config.Normalize();
            return config;
        }

        private static int RunExclusive(Func<int> action, int waitMilliseconds, bool boostNetworkStatus)
        {
            using (Mutex mutex = new Mutex(false, "Local\\CampusNetGuard-Operation"))
            {
                bool acquired;
                try { acquired = mutex.WaitOne(waitMilliseconds); }
                catch (AbandonedMutexException) { acquired = true; }
                if (!acquired) return 0;
                int originalPollPeriod = -1;
                try
                {
                    if (boostNetworkStatus) originalPollPeriod = NetworkStatusBoost.Begin();
                    return action();
                }
                finally
                {
                    if (boostNetworkStatus) NetworkStatusBoost.End(originalPollPeriod);
                    mutex.ReleaseMutex();
                }
            }
        }

        private static int Setup(string[] args)
        {
            string portal = GetOption(args, "--portal") ?? "http://eportal.hhu.edu.cn/";
            string username = GetOption(args, "--username");
            string service = GetOption(args, "--service") ?? "_service_1";
            string profiles = GetOption(args, "--profiles") ?? "Hohai University";
            string ssids = GetOption(args, "--ssids") ?? "";
            string adapters = GetOption(args, "--adapters") ?? "";

            Console.WriteLine("CampusNetGuard 本地配置（密码不会显示，也不会写入日志或命令行）");
            if (string.IsNullOrWhiteSpace(username))
            {
                Console.Write("校园网账号: ");
                username = Console.ReadLine();
            }
            if (string.IsNullOrWhiteSpace(username)) throw new InvalidOperationException("账号不能为空");

            if (GetOption(args, "--service") == null)
            {
                Console.WriteLine("出口服务: _service_0=校园网，_service_1=中国移动，_service_2=中国电信，_service_3=中国联通");
                Console.Write("出口服务代码 [" + service + "]: ");
                string inputService = Console.ReadLine();
                if (!string.IsNullOrWhiteSpace(inputService)) service = inputService.Trim();
            }

            if (GetOption(args, "--profiles") == null)
            {
                Console.Write("校园网 Windows 配置文件（多个用逗号分隔）[" + profiles + "]: ");
                string inputProfiles = Console.ReadLine();
                if (!string.IsNullOrWhiteSpace(inputProfiles)) profiles = inputProfiles.Trim();
            }

            if (GetOption(args, "--ssids") == null)
            {
                Console.Write("校园 Wi-Fi SSID（多个用逗号分隔；留空则仅按配置文件识别）: ");
                string inputSsids = Console.ReadLine();
                if (!string.IsNullOrWhiteSpace(inputSsids)) ssids = inputSsids.Trim();
            }

            if (GetOption(args, "--adapters") == null)
            {
                Console.Write("额外网卡名称或描述中的匹配词（可留空）: ");
                string inputAdapters = Console.ReadLine();
                if (!string.IsNullOrWhiteSpace(inputAdapters)) adapters = inputAdapters.Trim();
            }

            string password = ReadPasswordMasked("校园网密码: ");
            string confirm = ReadPasswordMasked("再次输入密码: ");
            if (!string.Equals(password, confirm, StringComparison.Ordinal))
                throw new InvalidOperationException("两次输入的密码不一致");
            if (password.Length == 0) throw new InvalidOperationException("密码不能为空");

            string protectedPassword = Vault.Protect(password);
            if (!string.Equals(password, Vault.Unprotect(protectedPassword), StringComparison.Ordinal))
                throw new CryptographicException("密码加解密自检失败");

            GuardConfig config = LoadConfigOrDefault();
            config.PortalUrl = portal;
            config.Username = username.Trim();
            config.PasswordProtected = protectedPassword;
            config.Service = service.Trim();
            config.CampusProfiles = SplitList(profiles);
            config.CampusSsids = SplitList(ssids);
            config.AdapterPatterns = SplitList(adapters);
            Directory.CreateDirectory(Paths.DataDir);
            string temp = Paths.ConfigFile + ".tmp";
            File.WriteAllText(temp, Json.Serialize(config), new UTF8Encoding(false));
            if (File.Exists(Paths.ConfigFile)) File.Replace(temp, Paths.ConfigFile, null);
            else File.Move(temp, Paths.ConfigFile);
            Console.WriteLine("配置已保存到 " + Paths.ConfigFile + "；密码已使用 Windows DPAPI（本机）加密。");
            return 0;
        }

        private static string GetOption(string[] args, string name)
        {
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i].Equals(name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            return null;
        }

        private static string[] SplitList(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return new string[0];
            return value.Split(new[] { ',', '，', ';', '；' }, StringSplitOptions.RemoveEmptyEntries)
                        .Select(delegate(string s) { return s.Trim(); })
                        .Where(delegate(string s) { return s.Length > 0; })
                        .ToArray();
        }

        private static string ReadPasswordMasked(string prompt)
        {
            Console.Write(prompt);
            StringBuilder password = new StringBuilder();
            try
            {
                while (true)
                {
                    ConsoleKeyInfo key = Console.ReadKey(true);
                    if (key.Key == ConsoleKey.Enter)
                    {
                        Console.WriteLine();
                        break;
                    }
                    if (key.Key == ConsoleKey.Backspace)
                    {
                        if (password.Length > 0)
                        {
                            password.Length--;
                            Console.Write("\b \b");
                        }
                        continue;
                    }
                    if (!char.IsControl(key.KeyChar))
                    {
                        password.Append(key.KeyChar);
                        Console.Write("*");
                    }
                }
            }
            catch
            {
                string fallback = Console.ReadLine();
                password.Append(fallback ?? "");
            }
            return password.ToString();
        }

        private static int RunSelfTest()
        {
            string ec = UrlEncoding.EncodeUriComponent("a b&中");
            if (ec != "a%20b%26%E4%B8%AD") throw new Exception("encodeURIComponent 自检失败: " + ec);
            if (UrlEncoding.DoubleEncode("a b&中") != "a%2520b%2526%25E4%25B8%25AD")
                throw new Exception("双重编码自检失败");
            string protectedValue = Vault.Protect("测试-Password-123");
            if (Vault.Unprotect(protectedValue) != "测试-Password-123") throw new Exception("DPAPI 自检失败");
            string testModulus = "C" + string.Concat(Enumerable.Repeat("1234567890abcdef", 7)) + "1234567890abcdf";
            string expectedRsa = "6a1dffbd92669054e8893cff1053091bfb73b58ca4590d356302f83682f7fc26" +
                                 "92351af9246a022f4d82013530c1355628b506e21e81091bd5c2de77f6a41c43";
            string actualRsa = RsaJsCompat.Encrypt("abc>111111111", "10001", testModulus);
            if (!string.Equals(actualRsa, expectedRsa, StringComparison.OrdinalIgnoreCase))
                throw new Exception("RSA 网页兼容自检失败\r\nEXPECTED=" + expectedRsa + "\r\nACTUAL  =" + actualRsa);
            string sampleHtml = "<input id='passwordEncrypt' value='true' />" +
                                "<script>var publicKeyExponent=\"10001\";" +
                                "var publicKeyModulus=\"" + testModulus + "\";" +
                                "function encryptedPassword(p){var k=RSAUtils.getKeyPair(publicKeyExponent,'',publicKeyModulus);return RSAUtils.encryptedString(k,p);}</script>";
            if (PortalClient.GetInputValue(sampleHtml, "passwordEncrypt") != "true")
                throw new Exception("登录页隐藏字段解析自检失败");
            string parsedExponent;
            string parsedModulus;
            PortalClient.FindRsaKey(sampleHtml, out parsedExponent, out parsedModulus);
            if (!string.Equals(parsedExponent, "10001", StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(parsedModulus, testModulus, StringComparison.OrdinalIgnoreCase))
                throw new Exception("登录页 RSA 公钥解析自检失败");
            GuardConfig testConfig = new GuardConfig();
            string redirectBody = "<script>window.location.href='http://eportal.hhu.edu.cn/eportal/index.jsp?" +
                                  "wlanuserip=10.0.0.2&amp;wlanacname=test&amp;mac=001122334455';</script>";
            string extracted = PortalClient.ExtractPortalTarget(
                redirectBody,
                new Uri("http://www.msftncsi.com/ncsi.txt"),
                testConfig);
            if (extracted != "http://eportal.hhu.edu.cn/eportal/index.jsp?wlanuserip=10.0.0.2&wlanacname=test&mac=001122334455")
                throw new Exception("认证跳转地址解析自检失败: " + extracted);
            bool usePrefix;
            string parsedPrefix = PortalClient.DetectUsernamePrefix(
                "<span id='Tj_yes' style='display:block'></span>",
                "var prefixValue='cmcc-';",
                out usePrefix);
            if (!usePrefix || parsedPrefix != "cmcc-") throw new Exception("账号前缀解析自检失败");
            NetworkSnapshot wiredHotspot = new NetworkSnapshot
            {
                AdapterName = "以太网 3",
                ProfileName = "Phone Hotspot",
                Ipv4Addresses = new List<string> { "192.168.43.100" },
                Gateways = new List<string> { "192.168.43.1" }
            };
            NetworkSnapshot wirelessCampus = new NetworkSnapshot
            {
                AdapterName = "WLAN",
                ProfileName = "Hohai University",
                IsWireless = true,
                Ipv4Addresses = new List<string> { "10.0.0.2" },
                Gateways = new List<string> { "10.0.0.1" }
            };
            NetworkSnapshot selectedWireless = NetworkManager.ChooseManagedSnapshot(
                new[] { wiredHotspot, wirelessCampus }, testConfig);
            if (selectedWireless == null || selectedWireless.AdapterName != "WLAN")
                throw new Exception("无线校园网活动网卡选择自检失败");

            NetworkSnapshot wiredCampus = new NetworkSnapshot
            {
                AdapterName = "以太网 3",
                ProfileName = "Hohai University",
                Ipv4Addresses = new List<string> { "10.0.0.2" },
                Gateways = new List<string> { "10.0.0.1" }
            };
            NetworkSnapshot wirelessHotspot = new NetworkSnapshot
            {
                AdapterName = "WLAN",
                ProfileName = "Phone Hotspot",
                IsWireless = true,
                Ipv4Addresses = new List<string> { "192.168.43.100" },
                Gateways = new List<string> { "192.168.43.1" }
            };
            NetworkSnapshot selectedWired = NetworkManager.ChooseManagedSnapshot(
                new[] { wirelessHotspot, wiredCampus }, testConfig);
            if (selectedWired == null || selectedWired.AdapterName != "以太网 3")
                throw new Exception("有线校园网活动网卡选择自检失败");
            if (NetworkManager.ChooseManagedSnapshot(new[] { wirelessHotspot }, testConfig) != null)
                throw new Exception("热点网络不应被识别为校园网");
            if (!NetworkManager.IsCampusWirelessNetwork(testConfig, new[] { "Other", "Hohai University" }))
                throw new Exception("校园 Wi-Fi SSID 识别自检失败");
            if (NetworkManager.IsCampusWirelessNetwork(testConfig, new[] { "Phone Hotspot" }))
                throw new Exception("热点 SSID 不应被识别为校园 Wi-Fi");
            Console.WriteLine("SELFTEST OK");
            return 0;
        }

        private static void PrintHelp()
        {
            Console.WriteLine("CampusNetGuard 1.0.0");
            Console.WriteLine("  setup          交互设置账号、加密密码和校园网络识别规则");
            Console.WriteLine("  run [--quiet] [--force]  执行一次完整检查、续租、DNS 修复和认证");
            Console.WriteLine("  keepalive [--quiet]  发送轻量保活请求，失效时立即完整认证");
            Console.WriteLine("  status         显示当前网络和联网状态（不修改系统）");
            Console.WriteLine("  diagnose       执行只读诊断");
            Console.WriteLine("  reset-network  手动对校园网网卡续租并恢复 DHCP DNS");
            Console.WriteLine("  selftest       运行内置自检");
        }
    }
}
