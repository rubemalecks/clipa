using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using Clipa.Core.Logging;

namespace Clipa.App.Services
{
    /// <summary>
    /// Configurações do usuário em %LOCALAPPDATA%\RBTech\Clipa\settings.json (versionado,
    /// escrita atômica; arquivo inválido é preservado como .bad e os padrões são usados).
    /// </summary>
    [DataContract]
    internal sealed class AppSettings
    {
        public const int CurrentVersion = 1;

        public AppSettings()
        {
            SetDefaults();
        }

        [DataMember(Order = 0)] public int Version { get; set; }
        /// <summary>Gravar o áudio de saída (o que toca nas caixas/fones). Padrão: ligado.</summary>
        [DataMember(Order = 1)] public bool RecordSystemAudio { get; set; }
        /// <summary>Gravar o microfone (entrada). Padrão: desligado; o usuário ativa nas configurações.</summary>
        [DataMember(Order = 2)] public bool RecordMicrophone { get; set; }
        [DataMember(Order = 3)] public int RecordFps { get; set; }
        [DataMember(Order = 4)] public bool RecordCursor { get; set; }
        /// <summary>false = qualidade alta (padrão); true = arquivo menor.</summary>
        [DataMember(Order = 5)] public bool RecordCompact { get; set; }

        private void SetDefaults()
        {
            Version = CurrentVersion;
            RecordSystemAudio = true;
            RecordMicrophone = false;
            RecordFps = 30;
            RecordCursor = true;
            RecordCompact = false;
        }

        // DataContractJsonSerializer não chama o construtor: membros ausentes no JSON ficam com
        // o valor padrão do tipo. Os padrões são aplicados antes da desserialização.
        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            SetDefaults();
        }

        public static string FilePath
        {
            get { return Path.Combine(AppPaths.DataDirectory, "settings.json"); }
        }

        public static AppSettings Load()
        {
            string path = FilePath;
            if (!File.Exists(path)) return new AppSettings();
            try
            {
                using (var fs = File.OpenRead(path))
                {
                    var s = (AppSettings)new DataContractJsonSerializer(typeof(AppSettings)).ReadObject(fs);
                    s.Normalize();
                    return s;
                }
            }
            catch (Exception ex)
            {
                Log.Warn("Configurações inválidas ({0}); usando padrões. Arquivo preservado como .bad", ex.Message);
                try
                {
                    File.Copy(path, path + ".bad", true);
                }
                catch (IOException)
                {
                }
                return new AppSettings();
            }
        }

        public void Save()
        {
            Normalize();
            Directory.CreateDirectory(AppPaths.DataDirectory);
            string path = FilePath;
            string tmp = path + ".tmp";
            using (var fs = File.Create(tmp))
            {
                new DataContractJsonSerializer(typeof(AppSettings)).WriteObject(fs, this);
            }
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
            Log.Info("Configurações salvas: áudio do sistema={0}, microfone={1}, fps={2}, cursor={3}, arquivo menor={4}",
                RecordSystemAudio, RecordMicrophone, RecordFps, RecordCursor, RecordCompact);
        }

        private void Normalize()
        {
            Version = CurrentVersion;
            if (RecordFps != 60) RecordFps = 30;
        }
    }
}
