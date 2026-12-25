// Cat cursor Lite - minimal DirectComposition interop (raw COM pointers, no external libs).
// Creates a D3D11 -> DXGI -> IDCompositionDevice chain, a composition target for the
// overlay HWND and one root visual that the WebView2 composition controller renders into.
using System;
using System.Runtime.InteropServices;

namespace CatCursorLite
{
    static class DComp
    {
        [DllImport("d3d11.dll")]
        static extern int D3D11CreateDevice(IntPtr adapter, int driverType, IntPtr software, uint flags, IntPtr featureLevels, uint featureLevelsCount, uint sdkVersion, out IntPtr device, out int featureLevel, out IntPtr context);

        [DllImport("dcomp.dll")]
        static extern int DCompositionCreateDevice(IntPtr dxgiDevice, ref Guid iid, out IntPtr device);

        static readonly Guid IID_IDXGIDevice = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
        static readonly Guid IID_IDCompositionDevice = new Guid("c37ea93a-e7aa-450d-b16f-9746cb0407f3");

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate int CommitFn(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate int CreateTargetForHwndFn(IntPtr self, IntPtr hwnd, int topmost, out IntPtr target);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate int CreateVisualFn(IntPtr self, out IntPtr visual);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate int SetRootFn(IntPtr self, IntPtr visual);

        public static T Fn<T>(IntPtr comObj, int slot) where T : class
        {
            IntPtr vtable = Marshal.ReadIntPtr(comObj);
            IntPtr fp = Marshal.ReadIntPtr(vtable, slot * IntPtr.Size);
            return (T)(object)Marshal.GetDelegateForFunctionPointer(fp, typeof(T));
        }

        public class Device
        {
            public IntPtr dcomp;
            public IntPtr target;
            public IntPtr visual;
            public object visualObject;
            public IntPtr d3d;
            public IntPtr dxgi;

            public void Commit()
            {
                if (dcomp != IntPtr.Zero) Fn<CommitFn>(dcomp, 3)(dcomp);
            }

            public void Dispose()
            {
                visualObject = null;
                Release(ref visual);
                Release(ref target);
                Release(ref dcomp);
                Release(ref dxgi);
                Release(ref d3d);
            }

            static void Release(ref IntPtr p)
            {
                if (p != IntPtr.Zero)
                {
                    try { Marshal.Release(p); } catch { }
                    p = IntPtr.Zero;
                }
            }
        }

        public static Device Create(IntPtr hwnd)
        {
            IntPtr d3d = IntPtr.Zero, ctx = IntPtr.Zero;
            int fl;
            int hr = D3D11CreateDevice(IntPtr.Zero, 1 /* HARDWARE */, IntPtr.Zero, 0x20 /* BGRA_SUPPORT */, IntPtr.Zero, 0, 7, out d3d, out fl, out ctx);
            if (hr < 0)
            {
                hr = D3D11CreateDevice(IntPtr.Zero, 5 /* WARP */, IntPtr.Zero, 0x20, IntPtr.Zero, 0, 7, out d3d, out fl, out ctx);
            }
            if (hr < 0) throw new Exception("D3D11CreateDevice failed 0x" + hr.ToString("X8"));
            if (ctx != IntPtr.Zero) Marshal.Release(ctx);

            Guid iidDxgi = IID_IDXGIDevice;
            IntPtr dxgi;
            hr = Marshal.QueryInterface(d3d, ref iidDxgi, out dxgi);
            if (hr < 0) throw new Exception("QI IDXGIDevice failed 0x" + hr.ToString("X8"));

            Guid iidDev = IID_IDCompositionDevice;
            IntPtr dcomp;
            hr = DCompositionCreateDevice(dxgi, ref iidDev, out dcomp);
            if (hr < 0) throw new Exception("DCompositionCreateDevice failed 0x" + hr.ToString("X8"));

            IntPtr target;
            hr = Fn<CreateTargetForHwndFn>(dcomp, 6)(dcomp, hwnd, 1, out target);
            if (hr < 0) throw new Exception("CreateTargetForHwnd failed 0x" + hr.ToString("X8"));

            IntPtr visual;
            hr = Fn<CreateVisualFn>(dcomp, 7)(dcomp, out visual);
            if (hr < 0) throw new Exception("CreateVisual failed 0x" + hr.ToString("X8"));

            hr = Fn<SetRootFn>(target, 3)(target, visual);
            if (hr < 0) throw new Exception("SetRoot failed 0x" + hr.ToString("X8"));

            Device d = new Device();
            d.dcomp = dcomp; d.target = target; d.visual = visual; d.d3d = d3d; d.dxgi = dxgi;
            d.visualObject = Marshal.GetObjectForIUnknown(visual);
            d.Commit();
            return d;
        }
    }
}