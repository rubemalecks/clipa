using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Clipa.Core.Logging;

namespace Clipa.Windows.Ocr
{
    /// <summary>
    /// Corretor ortográfico do Windows (ISpellChecker, Windows 8+), offline. Usado só para
    /// escolher, entre leituras do OCR, a palavra que existe no dicionário.
    /// </summary>
    internal sealed class SpellCheck : IDisposable
    {
        private readonly List<ISpellChecker> _checkers = new List<ISpellChecker>();
        private readonly Dictionary<string, bool> _cache = new Dictionary<string, bool>();
        private readonly HashSet<string> _english = LoadEnglish();

        /// <summary>
        /// Lista de palavras em inglês embutida (ENABLE, domínio público): telas têm muitos termos
        /// em inglês e o Windows costuma ter só o dicionário do idioma do sistema.
        /// </summary>
        private static HashSet<string> LoadEnglish()
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            try
            {
                using (var s = typeof(SpellCheck).Assembly.GetManifestResourceStream("Clipa.Ocr.en-words.txt.gz"))
                {
                    if (s == null) return set;
                    using (var gz = new System.IO.Compression.GZipStream(s, System.IO.Compression.CompressionMode.Decompress))
                    using (var r = new System.IO.StreamReader(gz))
                    {
                        string line;
                        while ((line = r.ReadLine()) != null) set.Add(line);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warn("[ocr] lista de palavras em inglês indisponível: {0}", ex.Message);
            }
            return set;
        }

        public SpellCheck(IEnumerable<string> languages)
        {
            try
            {
                var factory = (ISpellCheckerFactory)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("7AB36653-1796-484B-BDFA-E74F1DB7C1DC")));
                foreach (string lang in languages)
                {
                    int supported;
                    if (factory.IsSupported(lang, out supported) != 0 || supported == 0) continue;
                    ISpellChecker c;
                    if (factory.CreateSpellChecker(lang, out c) == 0 && c != null) _checkers.Add(c);
                }
                Marshal.ReleaseComObject(factory);
            }
            catch (Exception ex)
            {
                Log.Warn("[ocr] corretor ortográfico indisponível: {0}", ex.Message);
            }
        }

        public bool Available { get { return _checkers.Count > 0 || _english.Count > 0; } }

        /// <summary>A palavra existe em algum dos dicionários.</summary>
        public bool IsWord(string word)
        {
            if (string.IsNullOrEmpty(word)) return false;
            bool ok;
            if (_cache.TryGetValue(word, out ok)) return ok;
            ok = _english.Contains(word.ToLowerInvariant()) && (word == word.ToLowerInvariant() || char.IsUpper(word[0]));
            foreach (ISpellChecker c in _checkers)
            {
                if (ok) break;
                IEnumSpellingError errors;
                if (c.Check(word, out errors) != 0 || errors == null) continue;
                ISpellingError err;
                bool hasError = errors.Next(out err) == 0 && err != null;
                if (err != null) Marshal.ReleaseComObject(err);
                Marshal.ReleaseComObject(errors);
                if (!hasError)
                {
                    ok = true;
                    break;
                }
            }
            _cache[word] = ok;
            return ok;
        }

        /// <summary>Sugestões do dicionário (vazio se não houver).</summary>
        public List<string> Suggest(string word)
        {
            var list = new List<string>();
            foreach (ISpellChecker c in _checkers)
            {
                IEnumString e;
                if (c.Suggest(word, out e) != 0 || e == null) continue;
                var buf = new string[1];
                int fetched;
                while (e.Next(1, buf, out fetched) == 0 && fetched == 1) list.Add(buf[0]);
                Marshal.ReleaseComObject(e);
            }
            return list;
        }

        public void Dispose()
        {
            foreach (ISpellChecker c in _checkers) Marshal.ReleaseComObject(c);
            _checkers.Clear();
            _english.Clear();
        }

        [ComImport, Guid("8E018A9D-2415-4677-BF08-794EA61F94BB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISpellCheckerFactory
        {
            [PreserveSig] int get_SupportedLanguages(out IEnumString value);
            [PreserveSig] int IsSupported([MarshalAs(UnmanagedType.LPWStr)] string languageTag, out int value);
            [PreserveSig] int CreateSpellChecker([MarshalAs(UnmanagedType.LPWStr)] string languageTag, out ISpellChecker value);
        }

        [ComImport, Guid("B6FD0B71-E2BC-4653-8D05-F197E412770B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISpellChecker
        {
            [PreserveSig] int get_LanguageTag([MarshalAs(UnmanagedType.LPWStr)] out string value);
            [PreserveSig] int Check([MarshalAs(UnmanagedType.LPWStr)] string text, out IEnumSpellingError value);
            [PreserveSig] int Suggest([MarshalAs(UnmanagedType.LPWStr)] string word, out IEnumString value);
        }

        [ComImport, Guid("803E3BD4-2828-4410-8290-418D1D73C762"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IEnumSpellingError
        {
            [PreserveSig] int Next(out ISpellingError value);
        }

        [ComImport, Guid("B7C82D61-FBE8-4B47-9B27-6C0D2E0DE0A3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISpellingError
        {
        }

        [ComImport, Guid("00000101-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IEnumString
        {
            [PreserveSig] int Next(int celt, [Out, MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.LPWStr, SizeParamIndex = 0)] string[] rgelt, out int pceltFetched);
        }
    }
}
