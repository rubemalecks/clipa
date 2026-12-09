using System;
using System.IO;
using System.Reflection;

namespace Clipa.App.Services
{
    internal static class AppInfo
    {
        public static string Version
        {
            get
            {
                var attr = (AssemblyInformationalVersionAttribute)Attribute.GetCustomAttribute(
                    Assembly.GetExecutingAssembly(), typeof(AssemblyInformationalVersionAttribute));
                return attr != null ? attr.InformationalVersion : Assembly.GetExecutingAssembly().GetName().Version.ToString();
            }
        }

        public const string ProductName = "Clipa";
        public const string Company = "RBTech Soluções";
        public const string RepositoryUrl = "https://github.com/rubemalecks/clipa";
    }

    internal static class AppPaths
    {
        /// <summary>%LOCALAPPDATA%\RBTech\Clipa</summary>
        public static string DataDirectory
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RBTech", "Clipa");
            }
        }

        public static string LogsDirectory
        {
            get { return Path.Combine(DataDirectory, "logs"); }
        }

        /// <summary>Pasta padrão das capturas salvas explicitamente (Imagens\Clipa).</summary>
        public static string CapturesDirectory
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Clipa"); }
        }
    
        /// <summary>Pasta das gravações de tela (Vídeos\Clipa).</summary>
        public static string VideosDirectory
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Clipa"); }
        }
    }
}
