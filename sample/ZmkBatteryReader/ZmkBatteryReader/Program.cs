using System.Runtime.InteropServices;

namespace ZmkBatteryReader;

internal class Program
{
    // 対象キーボードの Bluetooth MACアドレス（定数）
    private const string DefaultMacAddress = "ef0fa9e4dc2f";

    static void Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;

        // 引数があればそれを、なければ定数を使用
        string targetMac = args.Length > 0 ? args[0] : DefaultMacAddress;

        var levels = ZmkGattReader.ReadByMac(targetMac);

        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine("=== CLEAVE HHJP バッテリー残量 ===");
        Console.ResetColor();

        if (levels.Count >= 2)
        {
            Console.WriteLine($"Central (親機)    : {levels[0]}");
            Console.WriteLine($"Peripheral (子機) : {levels[1]}");
        }
        else if (levels.Count == 1)
        {
            Console.WriteLine($"Central (親機)    : {levels[0]}");
        }
        else
        {
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine("未接続またはスリープ中です。");
            Console.ResetColor();
        }
    }
}

internal static class ZmkGattReader
{
    private static readonly Guid GuidBatteryService = new("0000180f-0000-1000-8000-00805f9b34fb");

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, IntPtr enumerator, IntPtr hwndParent, uint flags);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiEnumDeviceInterfaces(IntPtr deviceInfoSet, IntPtr deviceInfoData, ref Guid interfaceClassGuid, uint memberIndex, ref SpDeviceInterfaceData deviceInterfaceData);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr deviceInfoSet, ref SpDeviceInterfaceData deviceInterfaceData, IntPtr deviceInterfaceDetailData, uint deviceInterfaceDetailDataSize, out uint requiredSize, IntPtr deviceInfoData);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateFile(string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("BluetoothAPIs.dll", SetLastError = true)]
    private static extern int BluetoothGATTGetServices(IntPtr hDevice, ushort servicesBufferCount, [Out] BthLeGattService[]? servicesBuffer, out ushort servicesBufferActual, uint flags);

    [DllImport("BluetoothAPIs.dll", SetLastError = true)]
    private static extern int BluetoothGATTGetCharacteristics(IntPtr hDevice, ref BthLeGattService service, ushort characteristicsBufferCount, [Out] BthLeGattCharacteristic[]? characteristicsBuffer, out ushort characteristicsBufferActual, uint flags);

    [DllImport("BluetoothAPIs.dll", SetLastError = true)]
    private static extern int BluetoothGATTGetCharacteristicValue(IntPtr hDevice, ref BthLeGattCharacteristic characteristic, uint characteristicValueDataSize, IntPtr characteristicValue, out ushort characteristicValueSizeRequired, uint flags);

    [StructLayout(LayoutKind.Sequential)]
    private struct SpDeviceInterfaceData
    {
        public uint cbSize;
        public Guid InterfaceClassGuid;
        public uint Flags;
        public IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BthLeUuid
    {
        public byte IsShortUuid;
        public ushort ShortUuid;
        public Guid LongUuid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BthLeGattService
    {
        public BthLeUuid ServiceUuid;
        public ushort AttributeHandle;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BthLeGattCharacteristic
    {
        public ushort ServiceHandle;
        public BthLeUuid CharacteristicUuid;
        public ushort AttributeHandle;
        public ushort CharacteristicValueHandle;
        public byte IsBroadcastable;
        public byte IsReadable;
        public byte IsWritable;
        public byte IsWritableWithoutResponse;
        public byte IsSignedWritable;
        public byte IsNotifiable;
        public byte IsIndicatable;
        public byte HasExtendedProperties;
    }

    public static List<string> ReadByMac(string macAddress)
    {
        var results = new List<string>();
        Guid guid = GuidBatteryService;
        // DIGCF_PRESENT (0x02) | DIGCF_DEVICEINTERFACE (0x10)
        IntPtr hDevInfo = SetupDiGetClassDevs(ref guid, IntPtr.Zero, IntPtr.Zero, 0x12);
        if (hDevInfo == new IntPtr(-1)) return results;

        try
        {
            uint index = 0;
            while (true)
            {
                var did = new SpDeviceInterfaceData { cbSize = (uint)Marshal.SizeOf<SpDeviceInterfaceData>() };
                if (!SetupDiEnumDeviceInterfaces(hDevInfo, IntPtr.Zero, ref guid, index++, ref did)) break;

                SetupDiGetDeviceInterfaceDetail(hDevInfo, ref did, IntPtr.Zero, 0, out uint reqSize, IntPtr.Zero);
                if (reqSize == 0) continue;

                IntPtr detailBuf = Marshal.AllocHGlobal((int)reqSize);
                try
                {
                    Marshal.WriteInt32(detailBuf, IntPtr.Size == 8 ? 8 : 6);
                    if (SetupDiGetDeviceInterfaceDetail(hDevInfo, ref did, detailBuf, reqSize, out _, IntPtr.Zero))
                    {
                        string? path = Marshal.PtrToStringUni(IntPtr.Add(detailBuf, 4));
                        if (!string.IsNullOrEmpty(path) && path.Contains(macAddress, StringComparison.OrdinalIgnoreCase))
                        {
                            results.Add(ReadPath(path));
                        }
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(detailBuf);
                }
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(hDevInfo);
        }

        return results;
    }

    private static string ReadPath(string path)
    {
        const uint GenericRead = 0x80000000;
        const uint GenericWrite = 0x40000000;
        const uint FileShareReadWrite = 3;
        const uint OpenExisting = 3;

        IntPtr hDevice = CreateFile(path, GenericRead | GenericWrite, FileShareReadWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
        if (hDevice == new IntPtr(-1))
        {
            hDevice = CreateFile(path, GenericRead, FileShareReadWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
        }
        if (hDevice == new IntPtr(-1)) return "Error";

        try
        {
            BluetoothGATTGetServices(hDevice, 0, null, out ushort svcCount, 0);
            if (svcCount == 0) return "NoSvc";

            var svcs = new BthLeGattService[svcCount];
            BluetoothGATTGetServices(hDevice, svcCount, svcs, out svcCount, 0);

            var svc = svcs[0];
            BluetoothGATTGetCharacteristics(hDevice, ref svc, 0, null, out ushort charCount, 0);
            if (charCount == 0) return "NoChar";

            var chars = new BthLeGattCharacteristic[charCount];
            BluetoothGATTGetCharacteristics(hDevice, ref svc, charCount, chars, out charCount, 0);

            var characteristic = chars[0];
            // Flags = 1 (BLUETOOTH_GATT_FLAG_FORCE_READ_FROM_CACHE)
            BluetoothGATTGetCharacteristicValue(hDevice, ref characteristic, 0, IntPtr.Zero, out ushort reqSize, 1);
            if (reqSize == 0) return "ReqZero";

            IntPtr buf = Marshal.AllocHGlobal(reqSize);
            try
            {
                int hr = BluetoothGATTGetCharacteristicValue(hDevice, ref characteristic, reqSize, buf, out reqSize, 1);
                if (hr == 0)
                {
                    byte level = Marshal.ReadByte(buf, 4);
                    return $"{level}%";
                }
                return "Err";
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }
        }
        finally
        {
            CloseHandle(hDevice);
        }
    }
}
