using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace PasswordManager.Presentation.Configuration;

internal sealed class VaultConnectionCredential(string targetName)
{
    private const uint Generic = 1;
    private const uint PersistOnThisMachine = 2;
    private const int NotFound = 1168;
    private const int MaximumBlobSize = 2560;

    public string? Read()
    {
        if (!CredRead(targetName, Generic, 0, out var buffer))
        {
            var error = Marshal.GetLastWin32Error();
            return error == NotFound ? null : throw new Win32Exception(error);
        }

        try
        {
            var credential = Marshal.PtrToStructure<Credential>(buffer);
            return Marshal.PtrToStringUni(credential.Blob, checked((int)credential.BlobSize) / sizeof(char));
        }
        finally
        {
            CredFree(buffer);
        }
    }

    public static bool Fits(string connectionString) =>
        connectionString.Length <= MaximumBlobSize / sizeof(char);

    public void Write(string connectionString)
    {
        if (!Fits(connectionString))
            throw new ArgumentOutOfRangeException(nameof(connectionString));

        var buffer = Marshal.StringToCoTaskMemUni(connectionString);
        try
        {
            var credential = new Credential
            {
                Type = Generic,
                TargetName = targetName,
                BlobSize = (uint)(connectionString.Length * sizeof(char)),
                Blob = buffer,
                Persist = PersistOnThisMachine
            };
            if (!CredWrite(ref credential, 0))
                throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        finally
        {
            Marshal.ZeroFreeCoTaskMemUnicode(buffer);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Credential
    {
        public uint Flags;
        public uint Type;
        public string TargetName;
        public string? Comment;
        public FILETIME LastWritten;
        public uint BlobSize;
        public IntPtr Blob;
        public uint Persist;
        public uint AttributeCount;
        public IntPtr Attributes;
        public string? TargetAlias;
        public string? UserName;
    }

    [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CredRead(string target, uint type, uint flags, out IntPtr credential);

    [DllImport("advapi32.dll", EntryPoint = "CredWriteW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CredWrite(ref Credential credential, uint flags);

    [DllImport("advapi32.dll", ExactSpelling = true)]
    private static extern void CredFree(IntPtr credential);
}
