using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Clipa.Core.Geometry;
using Clipa.Core.Logging;
using Clipa.Windows.Interop;

namespace Clipa.Windows.Recording
{
    public sealed class RecordingOptions
    {
        public RecordingOptions()
        {
            Fps = 30;
            SystemAudio = true;
            Microphone = false;
            DrawCursor = true;
            CompactFile = false;
        }

        public int Fps { get; set; }
        public bool SystemAudio { get; set; }
        public bool Microphone { get; set; }
        public bool DrawCursor { get; set; }
        /// <summary>Prioriza arquivo menor (um pouco menos de nitidez em movimento).</summary>
        public bool CompactFile { get; set; }
    }

    public sealed class RecordingResult
    {
        public RecordingResult()
        {
            Warnings = new List<string>();
        }

        public string FilePath { get; set; }
        public bool Saved { get; set; }
        public TimeSpan Duration { get; set; }
        public long Frames { get; set; }
        public long DroppedFrames { get; set; }
        public long FileBytes { get; set; }
        public double AvgCaptureMs { get; set; }
        public bool HasAudio { get; set; }
        public string Encoder { get; set; }
        public string Error { get; set; }
        public IList<string> Warnings { get; private set; }
    }

    /// <summary>
    /// Grava uma região do desktop (pixels físicos globais) ao vivo, sem congelar a tela:
    /// GDI BitBlt a cada quadro + cursor, codificado em H.264/MP4 pelo Media Foundation, com áudio
    /// do sistema (loopback) e/ou microfone mixados em AAC.
    /// </summary>
    public sealed class ScreenRecorder
    {
        private readonly PixelRect _region;
        private readonly string _path;
        private readonly RecordingOptions _options;
        private readonly ManualResetEvent _ready = new ManualResetEvent(false);
        private readonly RecordingResult _result = new RecordingResult();
        private readonly Stopwatch _clock = new Stopwatch();
        private Thread _thread;
        private volatile bool _stop;
        private volatile bool _discard;
        private Exception _startError;
        private readonly Dictionary<IntPtr, NativeMethods.POINT> _hotspots = new Dictionary<IntPtr, NativeMethods.POINT>();

        public ScreenRecorder(PixelRect region, string path, RecordingOptions options)
        {
            // H.264 exige dimensões pares.
            _region = PixelRect.FromXYWH(region.Left, region.Top, region.Width & ~1, region.Height & ~1);
            if (_region.Width < 16 || _region.Height < 16) throw new ArgumentException("Região pequena demais para gravar.");
            _path = path;
            _options = options ?? new RecordingOptions();
            _result.FilePath = path;
        }

        public PixelRect Region { get { return _region; } }

        public TimeSpan Elapsed { get { return _clock.Elapsed; } }

        /// <summary>Inicia e só retorna quando o primeiro quadro pode ser gravado (ou lança o erro).</summary>
        public IList<string> Start()
        {
            _thread = new Thread(Run) { IsBackground = false, Name = "Clipa.Recorder" };
            _thread.SetApartmentState(ApartmentState.MTA);
            _thread.Start();
            _ready.WaitOne();
            if (_startError != null)
            {
                _thread.Join();
                throw new InvalidOperationException(_startError.Message, _startError);
            }
            return _result.Warnings;
        }

        /// <summary>Encerra e finaliza o MP4 (bloqueia até o arquivo estar completo).</summary>
        public RecordingResult Stop()
        {
            _stop = true;
            if (_thread != null) _thread.Join();
            return _result;
        }

        /// <summary>Encerra e apaga o arquivo.</summary>
        public RecordingResult Discard()
        {
            _discard = true;
            return Stop();
        }

        private void Run()
        {
            Mp4Writer writer = null;
            AudioMixer mixer = null;
            IntPtr screenDc = IntPtr.Zero, memDc = IntPtr.Zero, dib = IntPtr.Zero, old = IntPtr.Zero;
            bool mfStarted = false, timerRaised = false;
            try
            {
                MF.MFStartup(MF.MF_VERSION, MF.MFSTARTUP_FULL);
                mfStarted = true;

                int w = _region.Width, h = _region.Height;
                screenDc = NativeMethods.GetDC(IntPtr.Zero);
                memDc = NativeMethods.CreateCompatibleDC(screenDc);
                var bmi = new NativeMethods.BITMAPINFO();
                bmi.bmiHeader.biSize = Marshal.SizeOf(typeof(NativeMethods.BITMAPINFOHEADER));
                bmi.bmiHeader.biWidth = w;
                bmi.bmiHeader.biHeight = -h;
                bmi.bmiHeader.biPlanes = 1;
                bmi.bmiHeader.biBitCount = 32;
                IntPtr bits;
                dib = NativeMethods.CreateDIBSection(screenDc, ref bmi, NativeMethods.DIB_RGB_COLORS, out bits, IntPtr.Zero, 0);
                if (memDc == IntPtr.Zero || dib == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error(), "Falha ao preparar a captura de quadros.");
                old = NativeMethods.SelectObject(memDc, dib);

                mixer = new AudioMixer(null, _clock);
                mixer.AddSources(_options.SystemAudio, _options.Microphone);
                foreach (string warn in mixer.Warnings) _result.Warnings.Add(warn);

                writer = Mp4Writer.Create(_path, w, h, _options.Fps, mixer.SourceCount > 0, _options.CompactFile);
                _result.Encoder = writer.EncoderDescription;
                _result.HasAudio = writer.HasAudio;
                if (mixer.SourceCount > 0 && !writer.HasAudio)
                    _result.Warnings.Add("O vídeo será gravado sem áudio: " + writer.AudioError);

                if (writer.HasAudio)
                {
                    mixer.AttachWriter(writer);
                }
                else
                {
                    mixer.Stop();
                    mixer = null;
                }

                NativeMethods.timeBeginPeriod(1);
                timerRaised = true;
                long interval = 10000000L / _options.Fps;
                _clock.Start();
                if (mixer != null)
                {
                    mixer.AttachWriter(writer);
                    mixer.Start();
                }
                _ready.Set();
                Log.Info("[gravação] iniciada: região {0}, arquivo {1}", _region, _path);

                long slot = 0, frames = 0, dropped = 0;
                double captureMsTotal = 0;
                var sw = new Stopwatch();
                while (!_stop)
                {
                    long now = _clock.Elapsed.Ticks;
                    sw.Restart();
                    NativeMethods.BitBlt(memDc, 0, 0, w, h, screenDc, _region.Left, _region.Top,
                        NativeMethods.SRCCOPY | NativeMethods.CAPTUREBLT);
                    if (_options.DrawCursor) DrawCursor(memDc);
                    NativeMethods.GdiFlush();
                    captureMsTotal += sw.Elapsed.TotalMilliseconds;
                    writer.WriteVideo(bits, now, interval);
                    frames++;

                    long next = (slot + 1) * interval;
                    long after = _clock.Elapsed.Ticks;
                    if (after >= next)
                    {
                        long skip = after / interval;
                        dropped += skip - slot - 1 > 0 ? skip - slot - 1 : 0;
                        slot = skip + 1;
                    }
                    else
                    {
                        slot++;
                    }
                    long wait = slot * interval - _clock.Elapsed.Ticks;
                    if (wait > 0) Thread.Sleep((int)Math.Max(1, wait / 10000));
                }

                _result.Duration = _clock.Elapsed;
                _result.Frames = frames;
                _result.DroppedFrames = dropped;
                _result.AvgCaptureMs = frames > 0 ? captureMsTotal / frames : 0;
                if (mixer != null)
                {
                    Exception audioError = mixer.Stop();
                    mixer = null;
                    if (audioError != null) _result.Warnings.Add("Falha no áudio durante a gravação: " + audioError.Message);
                }
                writer.FinalizeFile();
                writer.Dispose();
                writer = null;

                if (_discard)
                {
                    File.Delete(_path);
                    Log.Info("[gravação] descartada pelo usuário");
                }
                else
                {
                    _result.Saved = true;
                    _result.FileBytes = new FileInfo(_path).Length;
                    Log.Info("[gravação] salva: {0} | {1:0.0} s, {2} quadros ({3} pulados), captura média {4:0.0} ms, {5:0.0} MB, áudio={6}",
                        _path, _result.Duration.TotalSeconds, frames, dropped, _result.AvgCaptureMs, _result.FileBytes / 1048576.0, _result.HasAudio);
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "[gravação] falha");
                _result.Error = ex.Message;
                if (!_ready.WaitOne(0)) _startError = ex;
                try { if (mixer != null) mixer.Stop(); } catch (Exception) { }
                try { if (writer != null) { writer.Dispose(); } } catch (Exception) { }
                try { if (File.Exists(_path) && !_result.Saved) File.Delete(_path); } catch (IOException) { }
            }
            finally
            {
                if (timerRaised) NativeMethods.timeEndPeriod(1);
                if (old != IntPtr.Zero) NativeMethods.SelectObject(memDc, old);
                if (dib != IntPtr.Zero) NativeMethods.DeleteObject(dib);
                if (memDc != IntPtr.Zero) NativeMethods.DeleteDC(memDc);
                if (screenDc != IntPtr.Zero) NativeMethods.ReleaseDC(IntPtr.Zero, screenDc);
                if (mfStarted)
                {
                    try { MF.MFShutdown(); } catch (Exception) { }
                }
                _clock.Stop();
                _ready.Set();
            }
        }

        private void DrawCursor(IntPtr memDc)
        {
            var ci = new NativeMethods.CURSORINFO();
            ci.cbSize = Marshal.SizeOf(typeof(NativeMethods.CURSORINFO));
            if (!NativeMethods.GetCursorInfo(ref ci) || (ci.flags & NativeMethods.CURSOR_SHOWING) == 0 || ci.hCursor == IntPtr.Zero) return;

            NativeMethods.POINT hot;
            if (!_hotspots.TryGetValue(ci.hCursor, out hot))
            {
                NativeMethods.ICONINFO ii;
                if (NativeMethods.GetIconInfo(ci.hCursor, out ii))
                {
                    hot.X = ii.xHotspot;
                    hot.Y = ii.yHotspot;
                    if (ii.hbmMask != IntPtr.Zero) NativeMethods.DeleteObject(ii.hbmMask);
                    if (ii.hbmColor != IntPtr.Zero) NativeMethods.DeleteObject(ii.hbmColor);
                }
                _hotspots[ci.hCursor] = hot;
            }
            int x = ci.ptScreenPos.X - hot.X - _region.Left;
            int y = ci.ptScreenPos.Y - hot.Y - _region.Top;
            if (x > _region.Width || y > _region.Height || x < -64 || y < -64) return;
            NativeMethods.DrawIconEx(memDc, x, y, ci.hCursor, 0, 0, 0, IntPtr.Zero, NativeMethods.DI_NORMAL);
        }
    }
}
