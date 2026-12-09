using System;
using System.Runtime.InteropServices;
using Clipa.Windows.Interop;

namespace Clipa.Windows.Recording
{
    /// <summary>Leitura de conferência de um MP4 (Source Reader): dimensões, quadros e áudio.</summary>
    public sealed class Mp4ProbeResult
    {
        public int Width { get; set; }
        public int Height { get; set; }
        public long VideoSamples { get; set; }
        public double VideoSeconds { get; set; }
        public bool HasAudio { get; set; }
        public long AudioSamples { get; set; }
        public double AudioSeconds { get; set; }

        public override string ToString()
        {
            return string.Format("vídeo {0}x{1}, {2} quadros, {3:0.00} s; áudio: {4}",
                Width, Height, VideoSamples, VideoSeconds,
                HasAudio ? string.Format("{0} pacotes, {1:0.00} s", AudioSamples, AudioSeconds) : "não");
        }
    }

    public static class Mp4Probe
    {
        private const int FirstAudioStream = unchecked((int)0xFFFFFFFD);

        public static Mp4ProbeResult Read(string path)
        {
            var r = new Mp4ProbeResult();
            MF.MFStartup(MF.MF_VERSION, MF.MFSTARTUP_FULL);
            IMFSourceReader reader = null;
            try
            {
                MF.MFCreateSourceReaderFromURL(path, null, out reader);
                IMFMediaType type;
                reader.GetCurrentMediaType(MF.MF_SOURCE_READER_FIRST_VIDEO_STREAM, out type);
                long size;
                ((IMFAttributes)type).GetUINT64(MF.MF_MT_FRAME_SIZE, out size);
                MF.Release(type);
                r.Width = (int)(size >> 32);
                r.Height = (int)(size & 0xFFFFFFFF);

                long last;
                r.VideoSamples = Count(reader, MF.MF_SOURCE_READER_FIRST_VIDEO_STREAM, out last);
                r.VideoSeconds = last / 1e7;
                try
                {
                    r.AudioSamples = Count(reader, FirstAudioStream, out last);
                    r.HasAudio = r.AudioSamples > 0;
                    r.AudioSeconds = last / 1e7;
                }
                catch (COMException)
                {
                    r.HasAudio = false; // sem trilha de áudio
                }
            }
            finally
            {
                MF.Release(reader);
                MF.MFShutdown();
            }
            return r;
        }

        /// <summary>Decodifica o quadro de índice <paramref name="index"/> como BGRA (linhas de cima para baixo).</summary>
        public static byte[] DecodeFrame(string path, int index, out int width, out int height)
        {
            width = height = 0;
            MF.MFStartup(MF.MF_VERSION, MF.MFSTARTUP_FULL);
            IMFSourceReader reader = null;
            IMFAttributes attrs = null;
            IMFMediaType type = null;
            try
            {
                MF.MFCreateAttributes(out attrs, 1);
                attrs.SetUINT32(MF.MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING, 1);
                MF.MFCreateSourceReaderFromURL(path, attrs, out reader);
                MF.MFCreateMediaType(out type);
                ((IMFAttributes)type).SetGUID(MF.MF_MT_MAJOR_TYPE, MF.MFMediaType_Video);
                ((IMFAttributes)type).SetGUID(MF.MF_MT_SUBTYPE, MF.MFVideoFormat_RGB32);
                reader.SetCurrentMediaType(MF.MF_SOURCE_READER_FIRST_VIDEO_STREAM, IntPtr.Zero, type);
                IMFMediaType current;
                reader.GetCurrentMediaType(MF.MF_SOURCE_READER_FIRST_VIDEO_STREAM, out current);
                long size;
                ((IMFAttributes)current).GetUINT64(MF.MF_MT_FRAME_SIZE, out size);
                int stride;
                try
                {
                    ((IMFAttributes)current).GetUINT32(MF.MF_MT_DEFAULT_STRIDE, out stride);
                }
                catch (COMException)
                {
                    stride = (int)(size >> 32) * 4;
                }
                MF.Release(current);
                width = (int)(size >> 32);
                height = (int)(size & 0xFFFFFFFF);

                for (int n = 0; ; )
                {
                    int actual, flags;
                    long ts;
                    IMFSample sample;
                    reader.ReadSample(MF.MF_SOURCE_READER_FIRST_VIDEO_STREAM, 0, out actual, out flags, out ts, out sample);
                    if (sample != null)
                    {
                        if (n++ == index)
                        {
                            IMFMediaBuffer buf;
                            sample.ConvertToContiguousBuffer(out buf);
                            IntPtr p;
                            int max, cur;
                            buf.Lock(out p, out max, out cur);
                            var data = new byte[width * height * 4];
                            int abs = Math.Abs(stride);
                            for (int y = 0; y < height; y++)
                            {
                                int srcRow = stride > 0 ? y : height - 1 - y;
                                Marshal.Copy(IntPtr.Add(p, srcRow * abs), data, y * width * 4, width * 4);
                            }
                            buf.Unlock();
                            MF.Release(buf);
                            MF.Release(sample);
                            return data;
                        }
                        MF.Release(sample);
                    }
                    if ((flags & MF.MF_SOURCE_READERF_ENDOFSTREAM) != 0) return null;
                }
            }
            finally
            {
                MF.Release(type);
                MF.Release(attrs);
                MF.Release(reader);
                MF.MFShutdown();
            }
        }

        private static long Count(IMFSourceReader reader, int stream, out long lastTimestamp)
        {
            long count = 0;
            lastTimestamp = 0;
            while (true)
            {
                int actual, flags;
                long ts;
                IMFSample sample;
                reader.ReadSample(stream, 0, out actual, out flags, out ts, out sample);
                if (sample != null)
                {
                    count++;
                    lastTimestamp = ts;
                    MF.Release(sample);
                }
                if ((flags & MF.MF_SOURCE_READERF_ENDOFSTREAM) != 0) break;
            }
            return count;
        }
    }
}
