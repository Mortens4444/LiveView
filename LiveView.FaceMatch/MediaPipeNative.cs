using System;
using System.Runtime.InteropServices;

namespace LiveView.FaceMatch
{
    /// <summary>The C interface of libmediapipe.dll that the face's points need (MediaPipe 1.2.0, mediapipe/tasks/c).</summary>
    internal static class MediaPipeNative
    {
        private const string Library = "mediapipe\\libmediapipe.dll";

        public const int Ok = 0;
        public const int Srgb = 1;
        public const int ImageMode = 1;
        public const int Windows = 3;

        [StructLayout(LayoutKind.Sequential)]
        public struct BaseOptions
        {
            public IntPtr ModelAssetBuffer;
            public uint ModelAssetBufferCount;
            public IntPtr ModelAssetPath;
            public int FileDescriptor;
            public int Delegate;
            public int HostEnvironment;
            public int HostSystem;
            public IntPtr HostVersion;
            public IntPtr CaBundlePath;
            public IntPtr AppId;
            public IntPtr AppVersion;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct Options
        {
            public BaseOptions Base;
            public int RunningMode;
            public int NumFaces;
            public float MinDetectionConfidence;
            public float MinPresenceConfidence;
            public float MinTrackingConfidence;
            [MarshalAs(UnmanagedType.U1)]
            public bool OutputBlendshapes;
            [MarshalAs(UnmanagedType.U1)]
            public bool OutputTransformationMatrixes;
            public IntPtr ResultCallback;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct Result
        {
            public IntPtr Landmarks; // a list of (pointer, count) pairs, one per face
            public uint LandmarksCount;
            public IntPtr Blendshapes;
            public uint BlendshapesCount;
            public IntPtr Matrixes;
            public uint MatrixesCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct PointList
        {
            public IntPtr Points;
            public uint Count;
        }

        /// <summary>The fields before x, y and z do not exist: the rest (visibility, presence, name) is not read.</summary>
        public const int PointSize = 40;

        [StructLayout(LayoutKind.Sequential)]
        public struct Matrix
        {
            public uint Rows;
            public uint Columns;
            public IntPtr Data; // column by column
        }

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int MpFaceLandmarkerCreate(ref Options options, out IntPtr landmarker, out IntPtr error);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int MpFaceLandmarkerDetectImage(IntPtr landmarker, IntPtr image, IntPtr processingOptions, out Result result, out IntPtr error);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern void MpFaceLandmarkerCloseResult(ref Result result);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int MpFaceLandmarkerClose(IntPtr landmarker, out IntPtr error);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int MpImageCreateFromUint8Data(int format, int width, int height, byte[] data, int size, out IntPtr image, out IntPtr error);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern void MpImageFree(IntPtr image);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern void MpErrorFree(IntPtr error);

        public static void Check(int status, IntPtr error)
        {
            var message = error == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(error);
            if (error != IntPtr.Zero)
            {
                MpErrorFree(error);
            }

            if (status != Ok)
            {
                throw new InvalidOperationException($"MediaPipe: {status} {message}");
            }
        }
    }
}
