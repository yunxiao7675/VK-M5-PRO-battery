using Microsoft.Win32.SafeHandles;
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace VkMouseBattery
{
    internal sealed class VkHidBatteryReader : IVkBatteryReader
    {
        private const uint DigcfPresent = 0x00000002;
        private const uint DigcfDeviceInterface = 0x00000010;
        private const uint GenericRead = 0x80000000;
        private const uint GenericWrite = 0x40000000;
        private const uint FileShareRead = 0x00000001;
        private const uint FileShareWrite = 0x00000002;
        private const uint OpenExisting = 3;
        private const int HidpStatusSuccess = 0x00110000;
        private static readonly Guid HidInterfaceGuid = new Guid("4D1E55B2-F16F-11CF-88CB-001111000030");

        public DeviceReading Read()
        {
            Guid interfaceGuid = HidInterfaceGuid;
            IntPtr infoSet = Native.SetupDiGetClassDevs(ref interfaceGuid, IntPtr.Zero, IntPtr.Zero,
                DigcfPresent | DigcfDeviceInterface);
            if (infoSet == IntPtr.Zero || infoSet == new IntPtr(-1))
                return DeviceReading.Unavailable("无法枚举 HID 设备：" + NativeError(Marshal.GetLastWin32Error()));

            bool found = false;
            string accessError = null;
            try
            {
                for (uint index = 0; ; index++)
                {
                    var interfaceData = new DeviceInterfaceData();
                    interfaceData.Size = Marshal.SizeOf(typeof(DeviceInterfaceData));
                    Guid guid = HidInterfaceGuid;
                    if (!Native.SetupDiEnumDeviceInterfaces(infoSet, IntPtr.Zero, ref guid, index, ref interfaceData))
                    {
                        int error = Marshal.GetLastWin32Error();
                        if (error != Native.ErrorNoMoreItems && error != Native.ErrorInvalidParameter)
                            return DeviceReading.Unavailable("枚举 HID 接口失败：" + NativeError(error));
                        break;
                    }

                    string path = GetInterfacePath(infoSet, ref interfaceData);
                    if (String.IsNullOrEmpty(path) || !IsVkReceiverPath(path)) continue;
                    found = true;

                    using (SafeFileHandle handle = Native.CreateFile(path, GenericRead | GenericWrite,
                        FileShareRead | FileShareWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero))
                    {
                        if (handle == null || handle.IsInvalid)
                        {
                            accessError = NativeError(Marshal.GetLastWin32Error());
                            continue;
                        }

                        var attributes = new HidAttributes();
                        attributes.Size = Marshal.SizeOf(typeof(HidAttributes));
                        if (!Native.HidD_GetAttributes(handle, ref attributes) ||
                            attributes.VendorId != VkProtocol.VendorId || attributes.ProductId != VkProtocol.ProductId)
                            continue;

                        IntPtr preparsed;
                        if (!Native.HidD_GetPreparsedData(handle, out preparsed))
                        {
                            accessError = NativeError(Marshal.GetLastWin32Error());
                            continue;
                        }

                        HidCapabilities caps;
                        int capStatus;
                        try { capStatus = Native.HidP_GetCaps(preparsed, out caps); }
                        finally { Native.HidD_FreePreparsedData(preparsed); }

                        if (capStatus != HidpStatusSuccess || caps.UsagePage != VkProtocol.UsagePage ||
                            caps.Usage != VkProtocol.Usage || caps.FeatureReportByteLength != VkProtocol.FeatureReportLength)
                            continue;

                        // VK HUB selects the downstream 2.4G device before asking for F7 status.
                        // Without F6/05, the receiver may return the keyboard channel (type 1).
                        byte[] selectMouse = VkProtocol.BuildFeatureCommand(VkProtocol.SelectDeviceCommand,
                            VkProtocol.MouseDeviceSelector);
                        if (!Native.HidD_SetFeature(handle, selectMouse, selectMouse.Length))
                            return DeviceReading.Unavailable("接收器拒绝鼠标通道选择：" + NativeError(Marshal.GetLastWin32Error()));
                        Thread.Sleep(10);

                        byte[] command = VkProtocol.BuildFeatureCommand(VkProtocol.StatusCommand);
                        if (!Native.HidD_SetFeature(handle, command, command.Length))
                            return DeviceReading.Unavailable("接收器拒绝状态查询：" + NativeError(Marshal.GetLastWin32Error()));

                        Thread.Sleep(10); // Match the receiver's VK HUB feature-report turnaround time.
                        byte[] report = new byte[caps.FeatureReportByteLength];
                        report[0] = 0;
                        if (!Native.HidD_GetFeature(handle, report, report.Length))
                            return DeviceReading.Unavailable("读取接收器状态失败：" + NativeError(Marshal.GetLastWin32Error()));

                        byte[] payload = VkProtocol.NormalizeWindowsFeatureReport(report);
                        VkMouseStatus mouseStatus;
                        if (!VkProtocol.TryParseMouseStatus(payload, out mouseStatus))
                            return DeviceReading.Unavailable("已找到接收器，等待鼠标状态");
                        return VkProtocol.ToReading(mouseStatus);
                    }
                }
            }
            catch (Exception ex)
            {
                return DeviceReading.Unavailable("读取 HID 状态失败：" + ex.Message);
            }
            finally
            {
                Native.SetupDiDestroyDeviceInfoList(infoSet);
            }

            if (!found) return DeviceReading.Unavailable("未检测到 VK M5 PRO 2.4G 接收器");
            return DeviceReading.Unavailable("接收器正被其他软件占用" + (String.IsNullOrEmpty(accessError) ? "" : "（" + accessError + "）"));
        }

        private static bool IsVkReceiverPath(string path)
        {
            string lower = path.ToLowerInvariant();
            return lower.Contains("vid_374a&pid_a329") && lower.Contains("mi_02");
        }

        private static string GetInterfacePath(IntPtr infoSet, ref DeviceInterfaceData data)
        {
            int required;
            Native.SetupDiGetDeviceInterfaceDetail(infoSet, ref data, IntPtr.Zero, 0, out required, IntPtr.Zero);
            if (required <= 0) return null;
            IntPtr detail = Marshal.AllocHGlobal(required);
            try
            {
                Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
                if (!Native.SetupDiGetDeviceInterfaceDetail(infoSet, ref data, detail, required, out required, IntPtr.Zero))
                    return null;
                return Marshal.PtrToStringUni(IntPtr.Add(detail, 4));
            }
            finally { Marshal.FreeHGlobal(detail); }
        }

        private static string NativeError(int error)
        {
            if (error == 5 || error == 32 || error == 33) return "设备忙或访问被拒绝";
            if (error == 2 || error == 1167) return "设备未连接";
            try { return new Win32Exception(error).Message; }
            catch { return "Windows 错误 " + error; }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DeviceInterfaceData
        {
            public int Size;
            public Guid InterfaceClassGuid;
            public int Flags;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HidAttributes
        {
            public int Size;
            public ushort VendorId;
            public ushort ProductId;
            public ushort VersionNumber;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HidCapabilities
        {
            public ushort Usage;
            public ushort UsagePage;
            public ushort InputReportByteLength;
            public ushort OutputReportByteLength;
            public ushort FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] Reserved;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] NumberLinkCollectionNodes;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] NumberInputButtonCaps;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] NumberInputValueCaps;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] NumberInputDataIndices;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] NumberOutputButtonCaps;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] NumberOutputValueCaps;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] NumberOutputDataIndices;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] NumberFeatureButtonCaps;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] NumberFeatureValueCaps;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] NumberFeatureDataIndices;
        }

        private static class Native
        {
            public const int ErrorNoMoreItems = 259;
            public const int ErrorInvalidParameter = 87;

            [DllImport("hid.dll", SetLastError = true)]
            public static extern void HidD_GetHidGuid(out Guid hidGuid);

            [DllImport("hid.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool HidD_GetAttributes(SafeFileHandle device, ref HidAttributes attributes);

            [DllImport("hid.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool HidD_GetPreparsedData(SafeFileHandle device, out IntPtr preparsedData);

            [DllImport("hid.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool HidD_FreePreparsedData(IntPtr preparsedData);

            [DllImport("hid.dll", SetLastError = true)]
            public static extern int HidP_GetCaps(IntPtr preparsedData, out HidCapabilities capabilities);

            [DllImport("hid.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool HidD_SetFeature(SafeFileHandle device, [In, Out] byte[] report, int reportLength);

            [DllImport("hid.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool HidD_GetFeature(SafeFileHandle device, [In, Out] byte[] report, int reportLength);

            [DllImport("setupapi.dll", SetLastError = true)]
            public static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, IntPtr enumerator, IntPtr hwndParent, uint flags);

            [DllImport("setupapi.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool SetupDiEnumDeviceInterfaces(IntPtr deviceInfoSet, IntPtr deviceInfoData,
                ref Guid interfaceClassGuid, uint memberIndex, ref DeviceInterfaceData deviceInterfaceData);

            [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "SetupDiGetDeviceInterfaceDetailW")]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr deviceInfoSet,
                ref DeviceInterfaceData deviceInterfaceData, IntPtr detailData, int detailDataSize,
                out int requiredSize, IntPtr deviceInfoData);

            [DllImport("setupapi.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateFileW")]
            public static extern SafeFileHandle CreateFile(string fileName, uint desiredAccess, uint shareMode,
                IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);
        }
    }
}
