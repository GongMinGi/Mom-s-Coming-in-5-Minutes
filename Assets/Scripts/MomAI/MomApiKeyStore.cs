#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
using System;
using System.Runtime.InteropServices;

namespace MomsComing.MomAI
{
    // Windows Credential Manager, scoped to this game and the signed-in user on this PC.
    internal static class MomApiKeyStore
    {
        private const string Target = "MomsComing/OpenAI";
        private const uint Generic = 1, LocalMachine = 2;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct Credential
        {
            public uint flags, type;
            public string targetName;
            public IntPtr comment;
            public uint lastWrittenLow, lastWrittenHigh, blobSize;
            public IntPtr blob;
            public uint persist, attributeCount;
            public IntPtr attributes, targetAlias;
            public string userName;
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern bool CredReadW(string target, uint type, uint flags, out IntPtr result);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern bool CredWriteW(ref Credential credential, uint flags);

        [DllImport("advapi32.dll", ExactSpelling = true)]
        private static extern void CredFree(IntPtr buffer);

        public static string Read()
        {
            if (!CredReadW(Target, Generic, 0, out var buffer)) return null;
            try
            {
                var item = Marshal.PtrToStructure<Credential>(buffer);
                if (item.blob == IntPtr.Zero || item.blobSize == 0 || item.blobSize > 1024 || item.blobSize % 2 != 0)
                    return null;
                return Marshal.PtrToStringUni(item.blob, (int)item.blobSize / 2);
            }
            finally { CredFree(buffer); }
        }

        public static bool Save(string key)
        {
            var item = new Credential
            {
                type = Generic, targetName = Target, userName = "OpenAI",
                persist = LocalMachine, blobSize = (uint)key.Length * 2,
                blob = Marshal.StringToCoTaskMemUni(key)
            };
            try { return CredWriteW(ref item, 0); }
            finally { Marshal.ZeroFreeCoTaskMemUnicode(item.blob); }
        }
    }
}
#endif
