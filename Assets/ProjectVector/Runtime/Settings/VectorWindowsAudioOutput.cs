using System;
using System.Runtime.InteropServices;

// Windows per-application routing, restricted to this process. Never changes
// the default endpoint for Windows or other applications. Windows exposes no
// public Unity device selector; isolate the versioned AudioPolicy ABI here.
// ABI reference: EarTrumpet IAudioPolicyConfigFactoryVariantFor21H2/Downlevel
// (https://github.com/File-New-Project/EarTrumpet, MIT). No external binary.
public sealed class VectorWindowsAudioOutput : IDisposable
{
    IntPtr factory;
    readonly uint pid=GetCurrentProcessId();
    readonly SetRoute set;
    readonly GetRoute get;
    readonly string[] original=new string[3];
    public VectorWindowsAudioOutput()
    {
        IntPtr name=HString("Windows.Media.Internal.AudioPolicyConfig");
        try
        {
            var modern=new Guid("ab3d4648-e242-459f-b02f-541c70306324");
            int hr=RoGetActivationFactory(name,ref modern,out factory);
            if(hr<0)
            {
                var legacy=new Guid("2a59116d-6c4f-45e0-a74f-707e3fef9258");
                Marshal.ThrowExceptionForHR(RoGetActivationFactory(name,ref legacy,out factory));
            }
            // IInspectable's six slots, followed by 19 unrelated policy methods.
            IntPtr table=Marshal.ReadIntPtr(factory);
            set=Marshal.GetDelegateForFunctionPointer<SetRoute>(Marshal.ReadIntPtr(table,25*IntPtr.Size));
            get=Marshal.GetDelegateForFunctionPointer<GetRoute>(Marshal.ReadIntPtr(table,26*IntPtr.Size));
            for(int role=0;role<3;role++)original[role]=Read(role);
        }
        catch { if(factory!=IntPtr.Zero)Marshal.Release(factory);factory=IntPtr.Zero;throw; }
        finally { WindowsDeleteString(name); }
    }
    public void Apply(string endpoint)
    {
        // null clears only this application's override and follows system default.
        string target=string.IsNullOrEmpty(endpoint)?null:@"\\?\SWD#MMDEVAPI#"+endpoint+"#{e6327cad-dcec-4949-ae8a-991e976a79d2}";
        var before=new string[3];for(int r=0;r<3;r++)before[r]=Read(r);
        try
        {
            for(int r=0;r<3;r++)Write(r,target);
            for(int r=0;r<3;r++)if(!string.Equals(Read(r)??"",target??"",StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Windows did not accept the output route");
        }
        catch { for(int r=0;r<3;r++)try{Write(r,before[r]);}catch{} throw; }
    }
    public string Read(int role)
    {
        Marshal.ThrowExceptionForHR(get(factory,pid,0,role,out IntPtr value));
        try { return value==IntPtr.Zero?null:Marshal.PtrToStringUni(WindowsGetStringRawBuffer(value,out uint length),(int)length); }
        finally { if(value!=IntPtr.Zero)WindowsDeleteString(value); }
    }
    void Write(int role,string endpoint)
    {
        IntPtr value=string.IsNullOrEmpty(endpoint)?IntPtr.Zero:HString(endpoint);
        try { Marshal.ThrowExceptionForHR(set(factory,pid,0,role,value)); }
        finally { if(value!=IntPtr.Zero)WindowsDeleteString(value); }
    }
    public void Dispose()
    {
        if(factory==IntPtr.Zero)return;
        // A user's Windows app-volume preference is restored when the game exits.
        for(int r=0;r<3;r++)try{Write(r,original[r]);}catch{}
        Marshal.Release(factory);factory=IntPtr.Zero;
    }
    static IntPtr HString(string value){Marshal.ThrowExceptionForHR(WindowsCreateString(value,(uint)value.Length,out IntPtr result));return result;}
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int SetRoute(IntPtr self,uint processId,int flow,int role,IntPtr endpoint);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetRoute(IntPtr self,uint processId,int flow,int role,out IntPtr endpoint);
    [DllImport("combase.dll")] static extern int RoGetActivationFactory(IntPtr name,ref Guid iid,out IntPtr factory);
    [DllImport("combase.dll",CharSet=CharSet.Unicode)] static extern int WindowsCreateString(string value,uint length,out IntPtr result);
    [DllImport("combase.dll")] static extern int WindowsDeleteString(IntPtr value);
    [DllImport("combase.dll")] static extern IntPtr WindowsGetStringRawBuffer(IntPtr value,out uint length);
    [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
}
