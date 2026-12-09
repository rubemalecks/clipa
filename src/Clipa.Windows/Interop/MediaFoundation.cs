using System;
using System.Runtime.InteropServices;

namespace Clipa.Windows.Interop
{
    /// <summary>
    /// Media Foundation (componente do Windows): Sink Writer para MP4/H.264 e Source Reader para
    /// conferência. Interfaces COM declaradas apenas com os métodos usados; os demais ocupam o
    /// lugar na vtable (a ordem segue mfobjects.h / mfreadwrite.h).
    /// </summary>
    internal static class MF
    {
        public const int MF_VERSION = 0x00020070;
        public const int MFSTARTUP_FULL = 0;
        public const int MF_SOURCE_READER_FIRST_VIDEO_STREAM = unchecked((int)0xFFFFFFFC);
        public const int MF_SOURCE_READERF_ENDOFSTREAM = 0x2;
        public const int MFVideoInterlace_Progressive = 2;
        public const int eAVEncH264VProfile_High = 100;
        public const int RateControl_UnconstrainedVBR = 2;
        public const int RateControl_Quality = 3;

        public static readonly Guid MF_MT_MAJOR_TYPE = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
        public static readonly Guid MF_MT_SUBTYPE = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
        public static readonly Guid MF_MT_AVG_BITRATE = new Guid("20332624-fb0d-4d9e-bd0d-cbf6786c102e");
        public static readonly Guid MF_MT_INTERLACE_MODE = new Guid("e2724bb8-e676-4806-b4b2-a8d6efb44ccd");
        public static readonly Guid MF_MT_FRAME_SIZE = new Guid("1652c33d-d6b2-4012-b834-72030849a37d");
        public static readonly Guid MF_MT_FRAME_RATE = new Guid("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");
        public static readonly Guid MF_MT_PIXEL_ASPECT_RATIO = new Guid("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6");
        public static readonly Guid MF_MT_DEFAULT_STRIDE = new Guid("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
        public static readonly Guid MF_MT_MPEG2_PROFILE = new Guid("ad76a80b-2d5c-4e0b-b375-64e520137036");
        public static readonly Guid MFMediaType_Video = new Guid("73646976-0000-0010-8000-00AA00389B71");
        public static readonly Guid MFVideoFormat_H264 = new Guid("34363248-0000-0010-8000-00AA00389B71");
        public static readonly Guid MFVideoFormat_RGB32 = new Guid("00000016-0000-0010-8000-00AA00389B71");
        public static readonly Guid MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS = new Guid("a634a91c-822b-41b9-a494-4de4643612b0");
        public static readonly Guid MF_SINK_WRITER_DISABLE_THROTTLING = new Guid("08b845d8-2b74-4afe-9d53-be16d2d5ae4f");
        public static readonly Guid MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING = new Guid("fb394f3d-ccf1-42ee-bbb3-f9b845d5681d");
        public static readonly Guid MFMediaType_Audio = new Guid("73647561-0000-0010-8000-00AA00389B71");
        public static readonly Guid MFAudioFormat_PCM = new Guid("00000001-0000-0010-8000-00AA00389B71");
        public static readonly Guid MFAudioFormat_AAC = new Guid("00001610-0000-0010-8000-00AA00389B71");
        public static readonly Guid MF_MT_AUDIO_NUM_CHANNELS = new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a");
        public static readonly Guid MF_MT_AUDIO_SAMPLES_PER_SECOND = new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba");
        public static readonly Guid MF_MT_AUDIO_BITS_PER_SAMPLE = new Guid("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");
        public static readonly Guid MF_MT_AUDIO_BLOCK_ALIGNMENT = new Guid("322de230-9eeb-43bd-ab7a-ff412251541d");
        public static readonly Guid MF_MT_AUDIO_AVG_BYTES_PER_SECOND = new Guid("1aab75c8-cfef-451c-ab95-ac034b8e1731");
        public static readonly Guid MF_MT_YUV_MATRIX = new Guid("3e23d450-2c75-4d25-a00e-b91670d12327");
        public static readonly Guid MF_MT_VIDEO_NOMINAL_RANGE = new Guid("c21b8ee5-b956-4071-8daf-325edf5cab11");
        public static readonly Guid CODECAPI_AVEncCommonRateControlMode = new Guid("1c0608e9-370c-4710-8a58-cb6181c42423");
        public static readonly Guid CODECAPI_AVEncCommonQuality = new Guid("fcbf57a3-7ea5-4b0c-9644-69b40c39c391");
        public static readonly Guid CODECAPI_AVEncCommonMeanBitRate = new Guid("f7222374-2144-4815-b550-a37f8e12ee52");

        [DllImport("mfplat.dll", PreserveSig = false)]
        public static extern void MFStartup(int version, int flags);

        [DllImport("mfplat.dll", PreserveSig = false)]
        public static extern void MFShutdown();

        [DllImport("mfplat.dll", PreserveSig = false)]
        public static extern void MFCreateMediaType(out IMFMediaType mediaType);

        [DllImport("mfplat.dll", PreserveSig = false)]
        public static extern void MFCreateSample(out IMFSample sample);

        [DllImport("mfplat.dll", PreserveSig = false)]
        public static extern void MFCreateMemoryBuffer(int maxLength, out IMFMediaBuffer buffer);

        [DllImport("mfplat.dll", PreserveSig = false)]
        public static extern void MFCreateAttributes(out IMFAttributes attributes, int initialSize);

        [DllImport("mfreadwrite.dll", PreserveSig = false)]
        public static extern void MFCreateSinkWriterFromURL([MarshalAs(UnmanagedType.LPWStr)] string url, IntPtr byteStream,
            IMFAttributes attributes, out IMFSinkWriter sinkWriter);

        [DllImport("mfreadwrite.dll", PreserveSig = false)]
        public static extern void MFCreateSourceReaderFromURL([MarshalAs(UnmanagedType.LPWStr)] string url,
            IMFAttributes attributes, out IMFSourceReader sourceReader);

        public static long Pack(int high, int low)
        {
            return ((long)high << 32) | (uint)low;
        }

        public static void Release(object com)
        {
            if (com != null && Marshal.IsComObject(com)) Marshal.ReleaseComObject(com);
        }
    }

    [ComImport, Guid("2cd2d921-c447-44a7-a13c-4adabfc247e3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMFAttributes
    {
        void _GetItem();
        void _GetItemType();
        void _CompareItem();
        void _Compare();
        void GetUINT32([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, out int value);
        void GetUINT64([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, out long value);
        void _GetDouble();
        void _GetGUID();
        void _GetStringLength();
        void _GetString();
        void _GetAllocatedString();
        void _GetBlobSize();
        void _GetBlob();
        void _GetAllocatedBlob();
        void _GetUnknown();
        void _SetItem();
        void _DeleteItem();
        void _DeleteAllItems();
        void SetUINT32([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, int value);
        void SetUINT64([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, long value);
        void _SetDouble();
        void SetGUID([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, [In, MarshalAs(UnmanagedType.LPStruct)] Guid value);
        void _SetString();
        void _SetBlob();
        void _SetUnknown();
        void _LockStore();
        void _UnlockStore();
        void _GetCount();
        void _GetItemByIndex();
        void _CopyAllItems();
    }

    /// <summary>Só é passado adiante; os atributos são acessados via cast para IMFAttributes.</summary>
    [ComImport, Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMFMediaType
    {
    }

    [ComImport, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMFSample
    {
        // 30 métodos de IMFAttributes
        void _a00(); void _a01(); void _a02(); void _a03(); void _a04(); void _a05(); void _a06(); void _a07(); void _a08(); void _a09();
        void _a10(); void _a11(); void _a12(); void _a13(); void _a14(); void _a15(); void _a16(); void _a17(); void _a18(); void _a19();
        void _a20(); void _a21(); void _a22(); void _a23(); void _a24(); void _a25(); void _a26(); void _a27(); void _a28(); void _a29();
        // IMFSample
        void _GetSampleFlags();
        void _SetSampleFlags();
        void _GetSampleTime();
        void SetSampleTime(long time);
        void _GetSampleDuration();
        void SetSampleDuration(long duration);
        void _GetBufferCount();
        void _GetBufferByIndex();
        void ConvertToContiguousBuffer(out IMFMediaBuffer buffer);
        void AddBuffer(IMFMediaBuffer buffer);
        void _RemoveBufferByIndex();
        void _RemoveAllBuffers();
        void _GetTotalLength();
        void _CopyToBuffer();
    }

    [ComImport, Guid("045FA593-8799-42b8-BC8D-8968C6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMFMediaBuffer
    {
        void Lock(out IntPtr buffer, out int maxLength, out int currentLength);
        void Unlock();
        void GetCurrentLength(out int length);
        void SetCurrentLength(int length);
        void GetMaxLength(out int length);
    }

    [ComImport, Guid("3137f1cd-fe5e-4805-a5d8-fb477448cb3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMFSinkWriter
    {
        void AddStream(IMFMediaType targetMediaType, out int streamIndex);
        void SetInputMediaType(int streamIndex, IMFMediaType inputMediaType, IMFAttributes encodingParameters);
        void BeginWriting();
        void WriteSample(int streamIndex, IMFSample sample);
        void _SendStreamTick();
        void _PlaceMarker();
        void _NotifyEndOfSegment();
        void _Flush();
        void FinalizeWriting();
        void _GetServiceForStream();
        void _GetStatistics();
    }

    [ComImport, Guid("70ae66f2-c809-4e4f-8915-bdcb406b7993"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMFSourceReader
    {
        void _GetStreamSelection();
        void _SetStreamSelection();
        void _GetNativeMediaType();
        void GetCurrentMediaType(int streamIndex, out IMFMediaType mediaType);
        void SetCurrentMediaType(int streamIndex, IntPtr reserved, IMFMediaType mediaType);
        void _SetCurrentPosition();
        void ReadSample(int streamIndex, int controlFlags, out int actualStreamIndex, out int streamFlags,
            out long timestamp, out IMFSample sample);
        void _Flush();
        void _GetServiceForStream();
        void _GetPresentationAttribute();
    }
}
