using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32;

namespace Reminders
{
    /// <summary>
    /// Windows toast notifications without the Windows SDK projection (which adds ~24 MB).
    /// Talks to the WinRT notification classes through raw COM vtable calls, and receives
    /// button clicks through a registered COM activator (INotificationActivationCallback),
    /// the same mechanism Microsoft's notifications library uses for desktop apps.
    /// </summary>
    public static unsafe class Toast
    {
        public const string AppId = "NudgeReminders";
        public const string ActivatedArg = "-ToastActivated";
        // Fixed CLSID of this app's notification activator
        private static readonly Guid ActivatorClsid = new("8B5D3E6A-4C1F-4A7E-9D2B-6F3A1C9E0B57");

        /// <summary>Raised (on a COM thread) when the user clicks a toast or one of its buttons.</summary>
        public static event Action<string>? Activated;

        private static uint _cookie;

        // Setup
        /// <summary>Registers the app with Windows (per user) and starts listening for clicks.</summary>
        public static void Initialize()
        {
            var exe = Environment.ProcessPath!;
            try
            {
                // Icon shown on the toast and in Settings > Notifications
                Directory.CreateDirectory(Store.DataDir);
                var iconPath = Path.Combine(Store.DataDir, "icon.png");
                var res = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.png"));
                if (res != null)
                {
                    using var fs = File.Create(iconPath);
                    res.Stream.CopyTo(fs);
                }

                using (var key = Registry.CurrentUser.CreateSubKey($@"Software\Classes\AppUserModelId\{AppId}"))
                {
                    key.SetValue("DisplayName", AppInfo.Name);
                    key.SetValue("IconUri", iconPath);
                    key.SetValue("CustomActivator", ActivatorClsid.ToString("B"));
                }
                using (var key = Registry.CurrentUser.CreateSubKey($@"Software\Classes\CLSID\{ActivatorClsid:B}\LocalServer32"))
                    key.SetValue("", $"\"{exe}\" {ActivatedArg}");

                // Registrations from earlier names
                foreach (var old in AppInfo.LegacyAppIds)
                    Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\AppUserModelId\{old}", throwOnMissingSubKey: false);

                Guid clsid = ActivatorClsid;
                int hr = CoRegisterClassObject(ref clsid, new ActivatorFactory(), CLSCTX_LOCAL_SERVER, REGCLS_MULTIPLEUSE, out _cookie);
                if (hr < 0) Logger.Write($"CoRegisterClassObject failed: 0x{hr:X8}");
            }
            catch (Exception ex)
            {
                Logger.Write("Toast setup failed: " + ex.Message);
            }
        }

        public static void Shutdown()
        {
            if (_cookie != 0) { CoRevokeClassObject(_cookie); _cookie = 0; }
        }

        // Show / remove
        /// <summary>Shows a toast from toast XML. Tag/group let it be removed later.</summary>
        public static void Show(string xml, string tag, string group)
        {
            IntPtr statics = IntPtr.Zero, notifier = IntPtr.Zero, xmlObj = IntPtr.Zero, xmlIo = IntPtr.Zero,
                   xmlDoc = IntPtr.Zero, factory = IntPtr.Zero, toast = IntPtr.Zero, toast2 = IntPtr.Zero;
            try
            {
                // XmlDocument + LoadXml
                using var xmlClass = new HString("Windows.Data.Xml.Dom.XmlDocument");
                using var toastClass = new HString("Windows.UI.Notifications.ToastNotification");
                using var managerClass = new HString("Windows.UI.Notifications.ToastNotificationManager");
                Check(RoActivateInstance(xmlClass.Handle, out xmlObj), "activate XmlDocument");
                Check(Marshal.QueryInterface(xmlObj, in IID_IXmlDocumentIO, out xmlIo), "IXmlDocumentIO");
                using (var hs = new HString(xml)) Check(Call(xmlIo, 6, hs.Handle), "LoadXml");
                Check(Marshal.QueryInterface(xmlObj, in IID_IXmlDocument, out xmlDoc), "IXmlDocument");

                // ToastNotification(xml)
                Check(RoGetActivationFactory(toastClass.Handle, ref IID_IToastNotificationFactory, out factory), "toast factory");
                Check(CallOut(factory, 6, xmlDoc, out toast), "CreateToastNotification");
                Check(Marshal.QueryInterface(toast, in IID_IToastNotification2, out toast2), "IToastNotification2");
                using (var t = new HString(tag)) Check(Call(toast2, 6, t.Handle), "put_Tag");
                using (var g = new HString(group)) Check(Call(toast2, 8, g.Handle), "put_Group");

                // ToastNotificationManager.CreateToastNotifier(AppId).Show(toast)
                Check(RoGetActivationFactory(managerClass.Handle, ref IID_IToastNotificationManagerStatics, out statics), "manager");
                using (var id = new HString(AppId)) Check(CallOut(statics, 7, id.Handle, out notifier), "CreateToastNotifier");
                Check(Call(notifier, 6, toast), "Show");
            }
            finally
            {
                foreach (var p in new[] { toast2, toast, factory, xmlDoc, xmlIo, xmlObj, notifier, statics })
                    if (p != IntPtr.Zero) Marshal.Release(p);
            }
        }

        /// <summary>Removes a shown toast from the screen and Action Center.</summary>
        public static void Remove(string tag, string group)
        {
            IntPtr statics2 = IntPtr.Zero, history = IntPtr.Zero;
            try
            {
                using var managerClass = new HString("Windows.UI.Notifications.ToastNotificationManager");
                Check(RoGetActivationFactory(managerClass.Handle, ref IID_IToastNotificationManagerStatics2, out statics2), "manager2");
                Check(CallOut(statics2, 6, out history), "get_History");
                using var t = new HString(tag);
                using var g = new HString(group);
                using var a = new HString(AppId);
                // RemoveGroupedTagWithId(tag, group, appId)
                var fn = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr, int>)VTable(history)[8];
                fn(history, t.Handle, g.Handle, a.Handle);
            }
            finally
            {
                if (history != IntPtr.Zero) Marshal.Release(history);
                if (statics2 != IntPtr.Zero) Marshal.Release(statics2);
            }
        }

        // Com helpers
        private static void** VTable(IntPtr obj) => *(void***)obj;

        private static int Call(IntPtr obj, int slot, IntPtr arg) =>
            ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)VTable(obj)[slot])(obj, arg);

        private static int CallOut(IntPtr obj, int slot, IntPtr arg, out IntPtr result)
        {
            IntPtr r;
            int hr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)VTable(obj)[slot])(obj, arg, &r);
            result = r;
            return hr;
        }

        private static int CallOut(IntPtr obj, int slot, out IntPtr result)
        {
            IntPtr r;
            int hr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)VTable(obj)[slot])(obj, &r);
            result = r;
            return hr;
        }

        private static void Check(int hr, string what)
        {
            if (hr < 0) throw new COMException($"{what} failed (0x{hr:X8})", hr);
        }

        private sealed class HString : IDisposable
        {
            public IntPtr Handle;
            public HString(string s) => Check(WindowsCreateString(s, (uint)s.Length, out Handle), "WindowsCreateString");
            public void Dispose() { if (Handle != IntPtr.Zero) { WindowsDeleteString(Handle); Handle = IntPtr.Zero; } }
        }

        private static Guid IID_IXmlDocumentIO = new("6CD0E74E-EE65-4489-9EBF-CA43E87BA637");
        private static Guid IID_IXmlDocument = new("F7F3A506-1E87-42D6-BCFB-B8C809FA5494");
        private static Guid IID_IToastNotificationFactory = new("04124B20-82C6-4229-B109-FD9ED4662B53");
        private static Guid IID_IToastNotification2 = new("9DFB9FD1-143A-490E-90BF-B9FBA7132DE7");
        private static Guid IID_IToastNotificationManagerStatics = new("50AC103F-D235-4598-BBEF-98FE4D1A3AD4");
        private static Guid IID_IToastNotificationManagerStatics2 = new("7AB93C52-0E48-4750-BA9D-1A4113981847");

        [DllImport("combase.dll")] private static extern int RoActivateInstance(IntPtr classId, out IntPtr instance);
        [DllImport("combase.dll")] private static extern int RoGetActivationFactory(IntPtr classId, ref Guid iid, out IntPtr factory);
        [DllImport("combase.dll", CharSet = CharSet.Unicode)] private static extern int WindowsCreateString(string s, uint length, out IntPtr hstring);
        [DllImport("combase.dll")] private static extern int WindowsDeleteString(IntPtr hstring);

        private const uint CLSCTX_LOCAL_SERVER = 4;
        private const uint REGCLS_MULTIPLEUSE = 1;
        [DllImport("ole32.dll")]
        private static extern int CoRegisterClassObject(ref Guid clsid, [MarshalAs(UnmanagedType.IUnknown)] object obj, uint context, uint flags, out uint cookie);
        [DllImport("ole32.dll")] private static extern int CoRevokeClassObject(uint cookie);

        // Activation (button clicks)
        [ComImport, Guid("00000001-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IClassFactory
        {
            [PreserveSig] int CreateInstance(IntPtr outer, ref Guid riid, out IntPtr obj);
            [PreserveSig] int LockServer(bool fLock);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct NotificationUserInputData
        {
            public IntPtr Key;
            public IntPtr Value;
        }

        [ComImport, Guid("53E31837-6600-4A81-9395-75CFFE746F94"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface INotificationActivationCallback
        {
            void Activate([MarshalAs(UnmanagedType.LPWStr)] string appUserModelId,
                          [MarshalAs(UnmanagedType.LPWStr)] string invokedArgs,
                          IntPtr data, uint count);
        }

        [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
        public sealed class Activator : INotificationActivationCallback
        {
            public void Activate(string appUserModelId, string invokedArgs, IntPtr data, uint count)
            {
                try { Activated?.Invoke(invokedArgs ?? ""); }
                catch (Exception ex) { Logger.Write("Toast activation: " + ex.Message); }
            }
        }

        [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
        private sealed class ActivatorFactory : IClassFactory
        {
            private static readonly Guid IID_IUnknown = new("00000000-0000-0000-C000-000000000046");
            private static readonly Guid IID_Callback = typeof(INotificationActivationCallback).GUID;

            public int CreateInstance(IntPtr outer, ref Guid riid, out IntPtr obj)
            {
                obj = IntPtr.Zero;
                if (outer != IntPtr.Zero) return unchecked((int)0x80040110);   // CLASS_E_NOAGGREGATION
                if (riid != IID_IUnknown && riid != IID_Callback) return unchecked((int)0x80004002); // E_NOINTERFACE
                obj = Marshal.GetComInterfaceForObject(new Activator(), typeof(INotificationActivationCallback));
                return 0;
            }

            public int LockServer(bool fLock) => 0;
        }

        // Args
        /// <summary>Encodes key/value pairs as toast arguments: action=complete&amp;id=…</summary>
        public static string Args(params (string key, string value)[] pairs) =>
            string.Join("&", Array.ConvertAll(pairs, p => Uri.EscapeDataString(p.key) + "=" + Uri.EscapeDataString(p.value)));

        public static System.Collections.Generic.Dictionary<string, string> ParseArgs(string args)
        {
            var d = new System.Collections.Generic.Dictionary<string, string>();
            foreach (var part in args.Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = part.Split('=', 2);
                d[Uri.UnescapeDataString(kv[0])] = kv.Length > 1 ? Uri.UnescapeDataString(kv[1]) : "";
            }
            return d;
        }

        public static string Escape(string s) => SecurityElement.Escape(s) ?? "";
    }
}
