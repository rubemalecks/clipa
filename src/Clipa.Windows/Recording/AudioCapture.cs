using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Clipa.Core.Logging;
using Clipa.Windows.Interop;

namespace Clipa.Windows.Recording
{
    /// <summary>Fila circular de amostras float intercaladas (estéreo).</summary>
    internal sealed class FloatFifo
    {
        private float[] _data = new float[Mp4Writer.AudioRate * Mp4Writer.AudioChannels];
        private int _read, _count;

        public int Count { get { return _count; } }

        public void Write(float[] src, int count)
        {
            if (_count + count > _data.Length)
            {
                var bigger = new float[Math.Max(_data.Length * 2, _count + count)];
                Read(bigger, _count, false);
                _data = bigger;
                _read = 0;
            }
            for (int i = 0; i < count; i++) _data[(_read + _count + i) % _data.Length] = src[i];
            _count += count;
        }

        /// <summary>Soma (mixa) até <paramref name="count"/> amostras em <paramref name="dst"/>; retorna quantas havia.</summary>
        public int MixInto(float[] dst, int count)
        {
            int n = Math.Min(count, _count);
            for (int i = 0; i < n; i++) dst[i] += _data[(_read + i) % _data.Length];
            Discard(n);
            return n;
        }

        public void Discard(int count)
        {
            int n = Math.Min(count, _count);
            _read = (_read + n) % _data.Length;
            _count -= n;
        }

        private void Read(float[] dst, int count, bool consume)
        {
            for (int i = 0; i < count; i++) dst[i] = _data[(_read + i) % _data.Length];
            if (consume) Discard(count);
        }
    }

    /// <summary>
    /// Captura WASAPI em modo compartilhado, convertida pelo Windows para float 48 kHz estéreo.
    /// Loopback = o que sai nas caixas/fones; caso contrário, microfone padrão.
    /// Deve ser criada e usada numa thread MTA.
    /// </summary>
    internal sealed class WasapiSource : IDisposable
    {
        private readonly bool _loopback;
        private IAudioClient _client;
        private IAudioCaptureClient _capture;
        private float[] _scratch = new float[4096];

        public WasapiSource(bool loopback)
        {
            _loopback = loopback;
            Fifo = new FloatFifo();
        }

        public string Name { get { return _loopback ? "áudio do sistema" : "microfone"; } }
        public FloatFifo Fifo { get; private set; }

        public void Start()
        {
            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;
            IntPtr format = IntPtr.Zero;
            try
            {
                enumerator = CoreAudio.CreateEnumerator();
                enumerator.GetDefaultAudioEndpoint(_loopback ? CoreAudio.eRender : CoreAudio.eCapture, CoreAudio.eConsole, out device);
                object o;
                device.Activate(CoreAudio.IID_IAudioClient, CoreAudio.CLSCTX_ALL, IntPtr.Zero, out o);
                _client = (IAudioClient)o;

                var wf = new CoreAudio.WAVEFORMATEX
                {
                    wFormatTag = CoreAudio.WAVE_FORMAT_IEEE_FLOAT,
                    nChannels = Mp4Writer.AudioChannels,
                    nSamplesPerSec = Mp4Writer.AudioRate,
                    wBitsPerSample = 32,
                    nBlockAlign = (short)(Mp4Writer.AudioChannels * 4),
                    nAvgBytesPerSec = Mp4Writer.AudioRate * Mp4Writer.AudioChannels * 4,
                    cbSize = 0
                };
                format = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(CoreAudio.WAVEFORMATEX)));
                Marshal.StructureToPtr(wf, format, false);

                int flags = CoreAudio.AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | CoreAudio.AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY;
                if (_loopback) flags |= CoreAudio.AUDCLNT_STREAMFLAGS_LOOPBACK;
                _client.Initialize(CoreAudio.AUDCLNT_SHAREMODE_SHARED, flags, 2000000, 0, format, IntPtr.Zero); // buffer de 200 ms

                object svc;
                _client.GetService(CoreAudio.IID_IAudioCaptureClient, out svc);
                _capture = (IAudioCaptureClient)svc;
                _client.Start();
                Log.Info("[gravação] {0}: captura iniciada (48 kHz estéreo)", Name);
            }
            finally
            {
                if (format != IntPtr.Zero) Marshal.FreeHGlobal(format);
                MF.Release(device);
                MF.Release(enumerator);
            }
        }

        /// <summary>Lê todos os pacotes disponíveis para a fila.</summary>
        public void Poll()
        {
            if (_capture == null) return;
            int packet;
            _capture.GetNextPacketSize(out packet);
            while (packet > 0)
            {
                IntPtr data;
                int frames, flags;
                long devPos, qpc;
                _capture.GetBuffer(out data, out frames, out flags, out devPos, out qpc);
                int samples = frames * Mp4Writer.AudioChannels;
                if (_scratch.Length < samples) _scratch = new float[samples];
                if ((flags & CoreAudio.AUDCLNT_BUFFERFLAGS_SILENT) != 0) Array.Clear(_scratch, 0, samples);
                else Marshal.Copy(data, _scratch, 0, samples);
                _capture.ReleaseBuffer(frames);
                Fifo.Write(_scratch, samples);
                _capture.GetNextPacketSize(out packet);
            }
        }

        public void Dispose()
        {
            try
            {
                if (_client != null) _client.Stop();
            }
            catch (COMException)
            {
            }
            MF.Release(_capture);
            MF.Release(_client);
            _capture = null;
            _client = null;
        }
    }

    /// <summary>
    /// Mixa as fontes de áudio no relógio da gravação: a cada ~10 ms entrega ao MP4 exatamente as
    /// amostras correspondentes ao tempo decorrido, completando com silêncio quando uma fonte
    /// (ex.: loopback sem som tocando) não produz dados. Mantém áudio e vídeo sincronizados.
    /// </summary>
    internal sealed class AudioMixer
    {
        private const int MaxQueueSamples = Mp4Writer.AudioRate * Mp4Writer.AudioChannels * 3 / 10; // 300 ms
        private const double StartDelaySeconds = 0.05;

        private Mp4Writer _writer;
        private readonly Stopwatch _clock;
        private readonly List<WasapiSource> _sources = new List<WasapiSource>();
        private Thread _thread;
        private volatile bool _stop;
        private Exception _error;

        public AudioMixer(Mp4Writer writer, Stopwatch clock)
        {
            _writer = writer;
            _clock = clock;
            Warnings = new List<string>();
        }

        public IList<string> Warnings { get; private set; }
        public int SourceCount { get { return _sources.Count; } }

        /// <summary>Inicializa as fontes (na thread MTA chamadora). Falha de uma fonte vira aviso.</summary>
        public void AddSources(bool systemAudio, bool microphone)
        {
            if (systemAudio) TryAdd(new WasapiSource(true));
            if (microphone) TryAdd(new WasapiSource(false));
        }

        private void TryAdd(WasapiSource s)
        {
            try
            {
                s.Start();
                _sources.Add(s);
            }
            catch (Exception ex)
            {
                string msg = string.Format("Não foi possível gravar o {0}: {1}", s.Name, ex.Message);
                Warnings.Add(msg);
                Log.Warn("[gravação] {0}", msg);
                s.Dispose();
            }
        }

        /// <summary>Liga ao arquivo e descarta o áudio acumulado antes do início do vídeo.</summary>
        public void AttachWriter(Mp4Writer writer)
        {
            _writer = writer;
            foreach (var s in _sources)
            {
                s.Poll();
                s.Fifo.Discard(s.Fifo.Count);
            }
        }

        public void Start()
        {
            if (_sources.Count == 0 || _writer == null) return;
            _thread = new Thread(Run) { IsBackground = true, Name = "Clipa.Audio" };
            _thread.SetApartmentState(ApartmentState.MTA);
            _thread.Start();
        }

        /// <summary>Para e devolve o erro da thread de áudio, se houve.</summary>
        public Exception Stop()
        {
            _stop = true;
            if (_thread != null) _thread.Join();
            foreach (var s in _sources) s.Dispose();
            _sources.Clear();
            return _error;
        }

        private void Run()
        {
            long written = 0; // quadros (amostras por canal) entregues
            float[] mix = new float[0];
            byte[] pcm = new byte[0];
            try
            {
                while (true)
                {
                    bool last = _stop;
                    foreach (var s in _sources)
                    {
                        s.Poll();
                        if (s.Fifo.Count > MaxQueueSamples) s.Fifo.Discard(s.Fifo.Count - MaxQueueSamples);
                    }

                    double seconds = _clock.Elapsed.TotalSeconds - StartDelaySeconds;
                    long target = (long)(Math.Max(0, seconds) * Mp4Writer.AudioRate);
                    long frames = Math.Min(target - written, Mp4Writer.AudioRate);
                    if (frames > 0)
                    {
                        int samples = (int)frames * Mp4Writer.AudioChannels;
                        if (mix.Length < samples) mix = new float[samples];
                        if (pcm.Length < samples * 2) pcm = new byte[samples * 2];
                        Array.Clear(mix, 0, samples);
                        foreach (var s in _sources) s.Fifo.MixInto(mix, samples);
                        for (int i = 0; i < samples; i++)
                        {
                            float v = mix[i];
                            if (v > 1f) v = 1f; else if (v < -1f) v = -1f;
                            short sv = (short)(v * 32767f);
                            pcm[i * 2] = (byte)sv;
                            pcm[i * 2 + 1] = (byte)(sv >> 8);
                        }
                        long time = written * 10000000L / Mp4Writer.AudioRate;
                        long dur = frames * 10000000L / Mp4Writer.AudioRate;
                        _writer.WriteAudio(pcm, samples * 2, time, dur);
                        written += frames;
                    }
                    if (last) break;
                    Thread.Sleep(10);
                }
            }
            catch (Exception ex)
            {
                _error = ex;
                Log.Error(ex, "[gravação] erro na thread de áudio");
            }
        }
    }
}
