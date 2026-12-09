using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Clipa.Core.Logging;
using Clipa.Windows.Interop;

namespace Clipa.Windows.Recording
{
    /// <summary>
    /// MP4 (H.264 + AAC opcional) via Media Foundation Sink Writer. Entrada de vídeo RGB32 top-down,
    /// entrada de áudio PCM 16 bits 48 kHz estéreo. Seguro para escrita a partir de duas threads MTA.
    /// </summary>
    internal sealed class Mp4Writer : IDisposable
    {
        public const int AudioRate = 48000;
        public const int AudioChannels = 2;

        private readonly object _lock = new object();
        private IMFSinkWriter _writer;
        private int _videoStream = -1;
        private int _audioStream = -1;
        private readonly int _width;
        private readonly int _height;
        private bool _finalized;

        private Mp4Writer(int width, int height)
        {
            _width = width;
            _height = height;
        }

        /// <summary>Ajustes do codificador (os padrões são os de produção; o autoteste pode variar).</summary>
        /// <remarks>
        /// Medição com quadros sintéticos 1080p30 em movimento (texto rolando + vídeo), PSNR de
        /// luminância: VBR por qualidade 72 = 40,2 dB / 7,5 Mbps; qualidade 100 = 44,5 dB / 14,9 Mbps;
        /// VBR 0,3 bpp = 48,3 dB / 15,5 Mbps (visualmente sem perdas). Telas paradas gastam bem menos.
        /// </remarks>
        public static int Quality = 100;
        /// <summary>Opção "arquivo menor": VBR por qualidade 90 (42,9 dB / 11,4 Mbps no mesmo teste).</summary>
        public static int CompactQuality = 90;
        public static double BitsPerPixel = 0.3;
        public static bool UseQualityMode = false;
        public static bool TagBt709 = false;
        public static int MinBitrate = 4000000;
        public static int MaxBitrate = 40000000;

        public bool HasAudio { get { return _audioStream >= 0; } }
        public string EncoderDescription { get; private set; }
        public string AudioError { get; private set; }

        /// <summary>
        /// Cria o arquivo tentando, em ordem: hardware + VBR por qualidade, hardware + VBR,
        /// software + VBR por qualidade, software padrão. Cada tentativa recomeça o arquivo.
        /// </summary>
        public static Mp4Writer Create(string path, int width, int height, int fps, bool withAudio, bool compact = false)
        {
            if (width % 2 != 0 || height % 2 != 0) throw new ArgumentException("Dimensões do vídeo devem ser pares.");
            int bitrate = SuggestBitrate(width, height, fps);
            bool useQuality = compact || UseQualityMode;
            int quality = compact ? CompactQuality : Quality;
            var attempts = new List<Tuple<bool, int, string>>
            {
                Tuple.Create(true, useQuality ? MF.RateControl_Quality : MF.RateControl_UnconstrainedVBR, useQuality ? "hardware, VBR por qualidade " + quality : "hardware, VBR"),
                Tuple.Create(true, MF.RateControl_Quality, "hardware, VBR por qualidade"),
                Tuple.Create(false, MF.RateControl_UnconstrainedVBR, "software, VBR"),
                Tuple.Create(false, -1, "software, padrão")
            };

            Exception last = null;
            foreach (var a in attempts)
            {
                var w = new Mp4Writer(width, height);
                try
                {
                    if (File.Exists(path)) File.Delete(path);
                    w.Open(path, fps, bitrate, a.Item1, a.Item2, withAudio, quality);
                    w.EncoderDescription = string.Format("H.264 {0}x{1} @ {2} fps, ~{3:0.0} Mbps, {4}", width, height, fps, bitrate / 1e6, a.Item3);
                    Log.Info("[gravação] codificador: {0}; áudio: {1}", w.EncoderDescription,
                        w.HasAudio ? "AAC 192 kbps" : (withAudio ? "falhou (" + w.AudioError + ")" : "desligado"));
                    return w;
                }
                catch (Exception ex)
                {
                    last = ex;
                    Log.Warn("[gravação] tentativa '{0}' falhou: {1}", a.Item3, ex.Message);
                    w.Dispose();
                }
            }
            try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { }
            throw new InvalidOperationException("Não foi possível iniciar o codificador de vídeo H.264 do Windows. " +
                "Em edições \"N\" do Windows instale o Media Feature Pack.", last);
        }

        /// <summary>~0,3 bit por pixel por quadro (4 a 40 Mbps): texto nítido mesmo com movimento.</summary>
        public static int SuggestBitrate(int width, int height, int fps)
        {
            double bps = (double)width * height * fps * BitsPerPixel;
            return (int)Math.Max(MinBitrate, Math.Min(MaxBitrate, bps));
        }

        private void Open(string path, int fps, int bitrate, bool hardware, int rateControl, bool withAudio, int quality)
        {
            IMFAttributes attrs = null;
            IMFMediaType outType = null, inType = null;
            IMFAttributes encParams = null;
            try
            {
                MF.MFCreateAttributes(out attrs, 2);
                attrs.SetUINT32(MF.MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS, hardware ? 1 : 0);
                attrs.SetUINT32(MF.MF_SINK_WRITER_DISABLE_THROTTLING, 1);
                MF.MFCreateSinkWriterFromURL(path, IntPtr.Zero, attrs, out _writer);

                MF.MFCreateMediaType(out outType);
                var o = (IMFAttributes)outType;
                o.SetGUID(MF.MF_MT_MAJOR_TYPE, MF.MFMediaType_Video);
                o.SetGUID(MF.MF_MT_SUBTYPE, MF.MFVideoFormat_H264);
                o.SetUINT32(MF.MF_MT_AVG_BITRATE, bitrate);
                o.SetUINT32(MF.MF_MT_INTERLACE_MODE, MF.MFVideoInterlace_Progressive);
                o.SetUINT32(MF.MF_MT_MPEG2_PROFILE, MF.eAVEncH264VProfile_High);
                o.SetUINT64(MF.MF_MT_FRAME_SIZE, MF.Pack(_width, _height));
                o.SetUINT64(MF.MF_MT_FRAME_RATE, MF.Pack(fps, 1));
                o.SetUINT64(MF.MF_MT_PIXEL_ASPECT_RATIO, MF.Pack(1, 1));
                if (TagBt709)
                {
                    o.SetUINT32(MF.MF_MT_YUV_MATRIX, 1);          // MFVideoTransferMatrix_BT709
                    o.SetUINT32(MF.MF_MT_VIDEO_NOMINAL_RANGE, 2); // MFNominalRange_16_235
                }
                _writer.AddStream(outType, out _videoStream);

                MF.MFCreateMediaType(out inType);
                var i = (IMFAttributes)inType;
                i.SetGUID(MF.MF_MT_MAJOR_TYPE, MF.MFMediaType_Video);
                i.SetGUID(MF.MF_MT_SUBTYPE, MF.MFVideoFormat_RGB32);
                i.SetUINT32(MF.MF_MT_INTERLACE_MODE, MF.MFVideoInterlace_Progressive);
                i.SetUINT64(MF.MF_MT_FRAME_SIZE, MF.Pack(_width, _height));
                i.SetUINT64(MF.MF_MT_FRAME_RATE, MF.Pack(fps, 1));
                i.SetUINT64(MF.MF_MT_PIXEL_ASPECT_RATIO, MF.Pack(1, 1));
                i.SetUINT32(MF.MF_MT_DEFAULT_STRIDE, _width * 4); // positivo = linhas de cima para baixo

                if (rateControl >= 0)
                {
                    MF.MFCreateAttributes(out encParams, 3);
                    encParams.SetUINT32(MF.CODECAPI_AVEncCommonRateControlMode, rateControl);
                    if (rateControl == MF.RateControl_Quality) encParams.SetUINT32(MF.CODECAPI_AVEncCommonQuality, quality);
                    else encParams.SetUINT32(MF.CODECAPI_AVEncCommonMeanBitRate, bitrate);
                }
                _writer.SetInputMediaType(_videoStream, inType, encParams);

                if (withAudio)
                {
                    try
                    {
                        AddAudioStream();
                    }
                    catch (Exception ex)
                    {
                        _audioStream = -1;
                        AudioError = ex.Message;
                    }
                }
                _writer.BeginWriting();
            }
            finally
            {
                MF.Release(encParams);
                MF.Release(inType);
                MF.Release(outType);
                MF.Release(attrs);
            }
        }

        private void AddAudioStream()
        {
            IMFMediaType outType = null, inType = null;
            try
            {
                MF.MFCreateMediaType(out outType);
                var o = (IMFAttributes)outType;
                o.SetGUID(MF.MF_MT_MAJOR_TYPE, MF.MFMediaType_Audio);
                o.SetGUID(MF.MF_MT_SUBTYPE, MF.MFAudioFormat_AAC);
                o.SetUINT32(MF.MF_MT_AUDIO_NUM_CHANNELS, AudioChannels);
                o.SetUINT32(MF.MF_MT_AUDIO_SAMPLES_PER_SECOND, AudioRate);
                o.SetUINT32(MF.MF_MT_AUDIO_BITS_PER_SAMPLE, 16);
                o.SetUINT32(MF.MF_MT_AUDIO_AVG_BYTES_PER_SECOND, 24000); // 192 kbps
                int stream;
                _writer.AddStream(outType, out stream);

                MF.MFCreateMediaType(out inType);
                var i = (IMFAttributes)inType;
                i.SetGUID(MF.MF_MT_MAJOR_TYPE, MF.MFMediaType_Audio);
                i.SetGUID(MF.MF_MT_SUBTYPE, MF.MFAudioFormat_PCM);
                i.SetUINT32(MF.MF_MT_AUDIO_NUM_CHANNELS, AudioChannels);
                i.SetUINT32(MF.MF_MT_AUDIO_SAMPLES_PER_SECOND, AudioRate);
                i.SetUINT32(MF.MF_MT_AUDIO_BITS_PER_SAMPLE, 16);
                i.SetUINT32(MF.MF_MT_AUDIO_BLOCK_ALIGNMENT, AudioChannels * 2);
                i.SetUINT32(MF.MF_MT_AUDIO_AVG_BYTES_PER_SECOND, AudioRate * AudioChannels * 2);
                _writer.SetInputMediaType(stream, inType, null);
                _audioStream = stream;
            }
            finally
            {
                MF.Release(inType);
                MF.Release(outType);
            }
        }

        public void WriteVideo(IntPtr bits, long time100ns, long duration100ns)
        {
            WriteSample(_videoStream, bits, _width * _height * 4, time100ns, duration100ns);
        }

        public void WriteAudio(byte[] pcm, int length, long time100ns, long duration100ns)
        {
            if (_audioStream < 0 || length <= 0) return;
            GCHandle h = GCHandle.Alloc(pcm, GCHandleType.Pinned);
            try
            {
                WriteSample(_audioStream, h.AddrOfPinnedObject(), length, time100ns, duration100ns);
            }
            finally
            {
                h.Free();
            }
        }

        private unsafe void WriteSample(int stream, IntPtr data, int length, long time, long duration)
        {
            IMFMediaBuffer buffer = null;
            IMFSample sample = null;
            try
            {
                MF.MFCreateMemoryBuffer(length, out buffer);
                IntPtr dst;
                int max, cur;
                buffer.Lock(out dst, out max, out cur);
                try
                {
                    Buffer.MemoryCopy((void*)data, (void*)dst, max, length);
                }
                finally
                {
                    buffer.Unlock();
                }
                buffer.SetCurrentLength(length);

                MF.MFCreateSample(out sample);
                sample.AddBuffer(buffer);
                sample.SetSampleTime(time);
                sample.SetSampleDuration(duration);
                lock (_lock)
                {
                    if (_finalized || _writer == null) return;
                    _writer.WriteSample(stream, sample);
                }
            }
            finally
            {
                MF.Release(sample);
                MF.Release(buffer);
            }
        }

        public void FinalizeFile()
        {
            lock (_lock)
            {
                if (_finalized || _writer == null) return;
                _finalized = true;
                _writer.FinalizeWriting();
            }
        }

        public void Dispose()
        {
            lock (_lock)
            {
                MF.Release(_writer);
                _writer = null;
            }
        }
    }
}
