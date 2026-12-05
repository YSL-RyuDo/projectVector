using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

// Read-only Core Audio enumeration. Does not record, change Windows defaults,
// initialize Vivox, or require a network connection.
public static class VectorWindowsAudioDevices
{
    public sealed class Device
    {
        public readonly string Id, Name;
        public Device(string id, string name) { Id=id; Name=name; }
    }
    public const string SystemDefault="Default System Device";
    public const string CommunicationsDefault="Default Communication Device";
    public static string ResolveOutput(string preference)
    {
        if(string.IsNullOrEmpty(preference)||preference==SystemDefault)return null;
        Enumerator api=null;Endpoint endpoint=null;
        try
        {
            api=(Enumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
            int hr=preference==CommunicationsDefault?api.GetDefaultAudioEndpoint(0,2,out endpoint):api.GetDevice(preference,out endpoint);
            if(hr<0||endpoint==null)return null;
            Marshal.ThrowExceptionForHR(endpoint.GetState(out uint state));if((state&1)==0)return null;
            Marshal.ThrowExceptionForHR(endpoint.GetId(out string id));return id;
        }
        finally {Release(endpoint);Release(api);}
    }
    public static List<Device> Read(bool input, out string error)
    {
        var devices=new List<Device>(); error=null;
        if(Environment.OSVersion.Platform!=PlatformID.Win32NT) return devices;
        Enumerator api=null; Collection collection=null;
        try
        {
            api=(Enumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
            int flow=input?1:0;
            AddDefault(api,flow,0,SystemDefault,"시스템 기본",devices);
            AddDefault(api,flow,2,CommunicationsDefault,"통신 기본",devices);
            Marshal.ThrowExceptionForHR(api.EnumAudioEndpoints(flow,1,out collection));
            Marshal.ThrowExceptionForHR(collection.GetCount(out uint count));
            for(uint i=0;i<count;i++)
            {
                Endpoint endpoint=null;
                try
                {
                    Marshal.ThrowExceptionForHR(collection.Item(i,out endpoint));
                    Marshal.ThrowExceptionForHR(endpoint.GetId(out string id));
                    devices.Add(new Device(id,Name(endpoint)));
                }
                finally { Release(endpoint); }
            }
        }
        catch(Exception ex) { error="오디오 장치 목록을 읽지 못했습니다 ("+ex.HResult.ToString("X8")+")"; }
        finally { Release(collection); Release(api); }
        return devices;
    }
    static void AddDefault(Enumerator api,int flow,int role,string id,string label,List<Device> devices)
    {
        Endpoint endpoint=null;
        try { if(api.GetDefaultAudioEndpoint(flow,role,out endpoint)>=0 && endpoint!=null)devices.Add(new Device(id,label+" · "+Name(endpoint))); }
        finally { Release(endpoint); }
    }
    static string Name(Endpoint endpoint)
    {
        PropertyStore store=null; var value=new PropVariant();
        try
        {
            Marshal.ThrowExceptionForHR(endpoint.OpenPropertyStore(0,out store));
            var key=new PropertyKey { format=new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), id=14 };
            Marshal.ThrowExceptionForHR(store.GetValue(ref key,out value));
            return value.type==31 ? Marshal.PtrToStringUni(value.pointer) : "오디오 장치";
        }
        finally { PropVariantClear(ref value); Release(store); }
    }
    static void Release(object value) { if(value!=null && Marshal.IsComObject(value))Marshal.ReleaseComObject(value); }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
    // Regression verification: reads only this game's output-session meter.
    // No loopback recording, microphone capture, or other applications' audio.
    public static float ProcessOutputPeak(string endpointId,uint processId)
    {
        Enumerator api=null;Endpoint endpoint=null;IntPtr manager=IntPtr.Zero,sessions=IntPtr.Zero;
        float peak=0;
        try
        {
            api=(Enumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
            Marshal.ThrowExceptionForHR(api.GetDevice(endpointId,out endpoint));
            var managerId=new Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");
            Marshal.ThrowExceptionForHR(endpoint.Activate(ref managerId,23,IntPtr.Zero,out manager));
            Marshal.ThrowExceptionForHR(Method<GetObject>(manager,5)(manager,out sessions));
            Marshal.ThrowExceptionForHR(Method<GetCount>(sessions,3)(sessions,out int count));
            for(int i=0;i<count;i++)
            {
                IntPtr session=IntPtr.Zero,control=IntPtr.Zero,meter=IntPtr.Zero;
                try
                {
                    Marshal.ThrowExceptionForHR(Method<GetItem>(sessions,4)(sessions,i,out session));
                    var controlId=new Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D");
                    if(Marshal.QueryInterface(session,ref controlId,out control)<0)continue;
                    Marshal.ThrowExceptionForHR(Method<GetCount>(control,14)(control,out int pid));
                    if((uint)pid!=processId)continue;
                    var meterId=new Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064");
                    if(Marshal.QueryInterface(session,ref meterId,out meter)<0)continue;
                    Marshal.ThrowExceptionForHR(Method<GetPeak>(meter,3)(meter,out float value));peak=Math.Max(peak,value);
                }
                finally {if(meter!=IntPtr.Zero)Marshal.Release(meter);if(control!=IntPtr.Zero)Marshal.Release(control);if(session!=IntPtr.Zero)Marshal.Release(session);}
            }
        }
        finally {if(sessions!=IntPtr.Zero)Marshal.Release(sessions);if(manager!=IntPtr.Zero)Marshal.Release(manager);Release(endpoint);Release(api);}
        return peak;
    }
    static T Method<T>(IntPtr instance,int slot) where T:Delegate=>Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance),slot*IntPtr.Size));
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetObject(IntPtr self,out IntPtr result);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetCount(IntPtr self,out int count);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetItem(IntPtr self,int index,out IntPtr item);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetPeak(IntPtr self,out float value);
#endif
    [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropVariant value);
    [StructLayout(LayoutKind.Sequential)] struct PropertyKey { public Guid format; public uint id; }
    [StructLayout(LayoutKind.Explicit,Size=24)] struct PropVariant { [FieldOffset(0)]public ushort type; [FieldOffset(8)]public IntPtr pointer; }
    [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Enumerator
    {
        [PreserveSig]int EnumAudioEndpoints(int flow,uint state,out Collection devices);
        [PreserveSig]int GetDefaultAudioEndpoint(int flow,int role,out Endpoint device);
        [PreserveSig]int GetDevice([MarshalAs(UnmanagedType.LPWStr)]string id,out Endpoint device);
        [PreserveSig]int RegisterEndpointNotificationCallback(IntPtr callback);
        [PreserveSig]int UnregisterEndpointNotificationCallback(IntPtr callback);
    }
    [ComImport,Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Collection
    {
        [PreserveSig]int GetCount(out uint count);
        [PreserveSig]int Item(uint index,out Endpoint device);
    }
    [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Endpoint
    {
        [PreserveSig]int Activate(ref Guid iid,uint context,IntPtr parameters,out IntPtr instance);
        [PreserveSig]int OpenPropertyStore(uint access,out PropertyStore store);
        [PreserveSig]int GetId([MarshalAs(UnmanagedType.LPWStr)]out string id);
        [PreserveSig]int GetState(out uint state);
    }
    [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface PropertyStore
    {
        [PreserveSig]int GetCount(out uint count);
        [PreserveSig]int GetAt(uint index,out PropertyKey key);
        [PreserveSig]int GetValue(ref PropertyKey key,out PropVariant value);
        [PreserveSig]int SetValue(ref PropertyKey key,ref PropVariant value);
        [PreserveSig]int Commit();
    }
}
