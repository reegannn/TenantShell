param([switch]$CompileOnly)

$ErrorActionPreference = 'Stop'
if (-not $IsWindows) { throw 'This probe requires Windows.' }

# This deliberately tests only whether a native Windows credential dialog can
# appear over the terminal and return focus after Cancel. It never signs in.
if (-not ('TerminalSpikeCredentialDialog' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;

public static class TerminalSpikeCredentialDialog
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct CredUiInfo
    {
        public uint Size;
        public IntPtr Parent;
        [MarshalAs(UnmanagedType.LPWStr)] public string Message;
        [MarshalAs(UnmanagedType.LPWStr)] public string Caption;
        public IntPtr Banner;
    }

    [DllImport("credui.dll", CharSet = CharSet.Unicode, EntryPoint = "CredUIPromptForWindowsCredentialsW")]
    private static extern uint Prompt(
        ref CredUiInfo info, uint authError, ref uint authPackage,
        IntPtr inputBuffer, uint inputSize, out IntPtr outputBuffer,
        out uint outputSize, ref bool save, uint flags);

    public static uint Show()
    {
        var info = new CredUiInfo {
            Size = (uint)Marshal.SizeOf<CredUiInfo>(),
            Parent = IntPtr.Zero,
            Message = "Cancel only. Do not enter a username or password. No sign-in will be attempted.",
            Caption = "TS-SPIKE-001 native dialog focus check",
            Banner = IntPtr.Zero
        };
        uint authPackage = 0;
        bool save = false;
        IntPtr outputBuffer = IntPtr.Zero;
        uint outputSize = 0;
        try
        {
            // CREDUIWIN_GENERIC. Do not prefill or request saved credentials.
            return Prompt(ref info, 0, ref authPackage, IntPtr.Zero, 0,
                out outputBuffer, out outputSize, ref save, 0x1);
        }
        finally
        {
            // Even an accidental OK cannot pass credentials back to the script.
            if (outputBuffer != IntPtr.Zero)
            {
                try
                {
                    var zeros = new byte[4096];
                    for (uint offset = 0; offset < outputSize; )
                    {
                        int count = (int)Math.Min((uint)zeros.Length, outputSize - offset);
                        Marshal.Copy(zeros, 0, IntPtr.Add(outputBuffer, checked((int)offset)), count);
                        offset += (uint)count;
                    }
                }
                finally { Marshal.FreeCoTaskMem(outputBuffer); }
            }
        }
    }
}
'@
}

if ($CompileOnly) {
    Write-Output 'native_dialog_interop_compile=pass'
    return
}

Write-Output 'TS_DIALOG_READY: Cancel the Windows credential dialog without entering anything.'
$result = [TerminalSpikeCredentialDialog]::Show()
if ($result -ne 1223) { throw "Expected Cancel (1223); dialog returned $result. No authentication was attempted by this probe." }
Write-Output 'native_dialog_cancel=pass'
Write-Output 'TS_FOCUS_RETURN: Type a local command to confirm terminal focus.'
