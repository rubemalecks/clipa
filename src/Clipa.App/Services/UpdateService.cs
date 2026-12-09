using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using Clipa.Core.Logging;

namespace Clipa.App.Services
{
    internal sealed class UpdateInfo
    {
        public Version Latest;
        public string Tag;
        public string Notes;
        public string PageUrl;
        public string SetupUrl;
        public string SumsUrl;
        public bool IsNewer;
    }

    /// <summary>
    /// Atualização pelo próprio programa, só quando o usuário pede: consulta a última versão
    /// publicada no GitHub, baixa o instalador, confere o SHA-256 publicado junto e o executa
    /// em modo silencioso (ele fecha o Clipa, substitui e abre de novo). Nada é enviado além da
    /// requisição em si; não há verificação automática em segundo plano.
    /// </summary>
    internal static class UpdateService
    {
        private const string LatestApi = "https://api.github.com/repos/rubemalecks/clipa/releases/latest";
        private const string SetupAsset = "Clipa-Setup.exe";
        private const string SumsAsset = "SHA256SUMS.txt";

        [DataContract]
        private sealed class Release
        {
            [DataMember(Name = "tag_name")] public string TagName { get; set; }
            [DataMember(Name = "html_url")] public string HtmlUrl { get; set; }
            [DataMember(Name = "body")] public string Body { get; set; }
            [DataMember(Name = "assets")] public List<Asset> Assets { get; set; }
        }

        [DataContract]
        private sealed class Asset
        {
            [DataMember(Name = "name")] public string Name { get; set; }
            [DataMember(Name = "browser_download_url")] public string Url { get; set; }
        }

        private static HttpWebRequest Request(string url)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "Clipa-Updater";
            req.Timeout = 20000;
            req.ReadWriteTimeout = 30000;
            req.AllowAutoRedirect = true;
            return req;
        }

        public static Version Current
        {
            get { return ParseVersion(AppInfo.Version) ?? new Version(0, 0); }
        }

        internal static Version ParseVersion(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return null;
            string t = tag.Trim().TrimStart('v', 'V');
            int dash = t.IndexOfAny(new[] { '-', '+', ' ' });
            if (dash > 0) t = t.Substring(0, dash);
            Version v;
            return Version.TryParse(t, out v) ? v : null;
        }

        public static UpdateInfo Check()
        {
            HttpWebRequest req = Request(LatestApi);
            req.Accept = "application/vnd.github+json";
            Release rel;
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (Stream s = resp.GetResponseStream())
            {
                rel = (Release)new DataContractJsonSerializer(typeof(Release)).ReadObject(s);
            }
            var info = new UpdateInfo { Tag = rel.TagName, Notes = rel.Body ?? "", PageUrl = rel.HtmlUrl, Latest = ParseVersion(rel.TagName) };
            if (rel.Assets != null)
                foreach (Asset a in rel.Assets)
                {
                    if (string.Equals(a.Name, SetupAsset, StringComparison.OrdinalIgnoreCase)) info.SetupUrl = a.Url;
                    else if (string.Equals(a.Name, SumsAsset, StringComparison.OrdinalIgnoreCase)) info.SumsUrl = a.Url;
                }
            info.IsNewer = info.Latest != null && Normalize(info.Latest) > Normalize(Current) && info.SetupUrl != null;
            Log.Info("[atualização] atual {0}, publicada {1}, nova={2}", AppInfo.Version, rel.TagName, info.IsNewer);
            return info;
        }

        private static Version Normalize(Version v)
        {
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));
        }

        /// <summary>Baixa o instalador e confere o SHA-256. Retorna o caminho do arquivo verificado.</summary>
        public static string Download(UpdateInfo info, Action<int> progress)
        {
            if (info.SumsUrl == null) throw new InvalidOperationException("A versão publicada não tem o arquivo de verificação (SHA256SUMS.txt).");
            string expected = null;
            using (var resp = Request(info.SumsUrl).GetResponse())
            using (var r = new StreamReader(resp.GetResponseStream()))
            {
                string line;
                while ((line = r.ReadLine()) != null)
                {
                    string[] parts = line.Split(new[] { ' ', '\t', '*' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length == 2 && string.Equals(parts[1], SetupAsset, StringComparison.OrdinalIgnoreCase)) expected = parts[0].ToLowerInvariant();
                }
            }
            if (expected == null || expected.Length != 64) throw new InvalidOperationException("O SHA-256 do instalador não foi encontrado em SHA256SUMS.txt.");

            string dir = Path.Combine(AppPaths.DataDirectory, "updates");
            Directory.CreateDirectory(dir);
            foreach (string old in Directory.GetFiles(dir, "Clipa-Setup*.exe"))
            {
                try { File.Delete(old); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            string path = Path.Combine(dir, "Clipa-Setup-" + (info.Latest != null ? info.Latest.ToString() : "novo") + ".exe");
            string partial = path + ".part";

            using (var sha = SHA256.Create())
            {
                using (var resp = Request(info.SetupUrl).GetResponse())
                using (Stream src = resp.GetResponseStream())
                using (var dst = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    long total = resp.ContentLength, done = 0;
                    var buf = new byte[81920];
                    int n, last = -1;
                    while ((n = src.Read(buf, 0, buf.Length)) > 0)
                    {
                        dst.Write(buf, 0, n);
                        sha.TransformBlock(buf, 0, n, null, 0);
                        done += n;
                        int pct = total > 0 ? (int)(done * 100 / total) : -1;
                        if (pct != last && progress != null) progress(pct);
                        last = pct;
                    }
                }
                sha.TransformFinalBlock(new byte[0], 0, 0);
                string actual = BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
                if (actual != expected)
                {
                    File.Delete(partial);
                    Log.Warn("[atualização] SHA-256 não confere: esperado {0}, obtido {1}", expected, actual);
                    throw new InvalidOperationException("O arquivo baixado não confere com o SHA-256 publicado. Nada foi instalado.");
                }
            }
            if (File.Exists(path)) File.Delete(path);
            File.Move(partial, path);
            Log.Info("[atualização] instalador baixado e verificado: {0}", path);
            return path;
        }

        /// <summary>Executa o instalador em silêncio na pasta atual do Clipa, mantendo a escolha de iniciar com o Windows.</summary>
        public static void RunInstaller(string setupPath)
        {
            // Instalado (há Uninstall.exe ao lado): atualiza no mesmo lugar. Portátil: instala no padrão.
            string dir = Path.GetDirectoryName(System.Windows.Forms.Application.ExecutablePath);
            string args = "/silent" + (File.Exists(Path.Combine(dir, "Uninstall.exe")) ? " \"/dir=" + dir + "\"" : "") +
                          (Autostart.IsEnabled ? "" : " /noautostart");
            Log.Info("[atualização] executando o instalador: {0}", args);
            Process.Start(new ProcessStartInfo(setupPath, args) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(setupPath) });
        }
    }
}
