#Requires -Version 7.0

# 対象キーボードの Bluetooth MACアドレス（定数）
New-Variable -Name MacAddress -Value "ef0fa9e4dc2f" -Option Constant -Force

if (-not ("ZmkBatteryComplete" -as [type])) {
    Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public class ZmkBatteryComplete {
    static readonly Guid GUID_BATTERY = new Guid("0000180f-0000-1000-8000-00805f9b34fb");

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr SetupDiGetClassDevs(ref Guid ClassGuid, IntPtr Enumerator, IntPtr hwndParent, uint Flags);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetupDiEnumDeviceInterfaces(IntPtr DeviceInfoSet, IntPtr DeviceInfoData, ref Guid InterfaceClassGuid, uint MemberIndex, ref SP_DEVICE_INTERFACE_DATA DeviceInterfaceData);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr DeviceInfoSet, ref SP_DEVICE_INTERFACE_DATA DeviceInterfaceData, IntPtr DeviceInterfaceDetailData, uint DeviceInterfaceDetailDataSize, out uint RequiredSize, IntPtr DeviceInfoData);

    [DllImport("setupapi.dll", SetLastError = true)]
    static extern bool SetupDiDestroyDeviceInfoList(IntPtr DeviceInfoSet);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr CreateFile(string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool CloseHandle(IntPtr hObject);

    [DllImport("BluetoothAPIs.dll", SetLastError = true)]
    static extern int BluetoothGATTGetServices(IntPtr hDevice, ushort ServicesBufferCount, [Out] BTH_LE_GATT_SERVICE[] ServicesBuffer, out ushort ServicesBufferActual, uint Flags);

    [DllImport("BluetoothAPIs.dll", SetLastError = true)]
    static extern int BluetoothGATTGetCharacteristics(IntPtr hDevice, ref BTH_LE_GATT_SERVICE Service, ushort CharacteristicsBufferCount, [Out] BTH_LE_GATT_CHARACTERISTIC[] CharacteristicsBuffer, out ushort CharacteristicsBufferActual, uint Flags);

    [DllImport("BluetoothAPIs.dll", SetLastError = true)]
    static extern int BluetoothGATTGetCharacteristicValue(IntPtr hDevice, ref BTH_LE_GATT_CHARACTERISTIC Characteristic, uint CharacteristicValueDataSize, IntPtr CharacteristicValue, out ushort CharacteristicValueSizeRequired, uint Flags);

    [StructLayout(LayoutKind.Sequential)]
    struct SP_DEVICE_INTERFACE_DATA {
        public uint cbSize;
        public Guid InterfaceClassGuid;
        public uint Flags;
        public IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BTH_LE_UUID {
        public byte IsShortUuid;
        public ushort ShortUuid;
        public Guid LongUuid;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BTH_LE_GATT_SERVICE {
        public BTH_LE_UUID ServiceUuid;
        public ushort AttributeHandle;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BTH_LE_GATT_CHARACTERISTIC {
        public ushort ServiceHandle;
        public BTH_LE_UUID CharacteristicUuid;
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

    public static string[] ReadByMac(string macAddress) {
        var results = new List<string>();
        Guid guid = GUID_BATTERY;
        IntPtr hDevInfo = SetupDiGetClassDevs(ref guid, IntPtr.Zero, IntPtr.Zero, 0x12);
        if (hDevInfo == new IntPtr(-1)) return results.ToArray();

        try {
            uint index = 0;
            while (true) {
                var did = new SP_DEVICE_INTERFACE_DATA { cbSize = (uint)Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA)) };
                if (!SetupDiEnumDeviceInterfaces(hDevInfo, IntPtr.Zero, ref guid, index++, ref did)) break;

                uint reqSize = 0;
                SetupDiGetDeviceInterfaceDetail(hDevInfo, ref did, IntPtr.Zero, 0, out reqSize, IntPtr.Zero);
                if (reqSize == 0) continue;

                IntPtr detailBuf = Marshal.AllocHGlobal((int)reqSize);
                try {
                    Marshal.WriteInt32(detailBuf, IntPtr.Size == 8 ? 8 : 6);
                    if (SetupDiGetDeviceInterfaceDetail(hDevInfo, ref did, detailBuf, reqSize, out reqSize, IntPtr.Zero)) {
                        string path = Marshal.PtrToStringUni(IntPtr.Add(detailBuf, 4));
                        if (path.IndexOf(macAddress, StringComparison.OrdinalIgnoreCase) >= 0) {
                            results.Add(ReadPath(path));
                        }
                    }
                } finally {
                    Marshal.FreeHGlobal(detailBuf);
                }
            }
        } finally {
            SetupDiDestroyDeviceInfoList(hDevInfo);
        }
        return results.ToArray();
    }

    static string ReadPath(string path) {
        IntPtr hDevice = CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        if (hDevice == new IntPtr(-1)) hDevice = CreateFile(path, 0x80000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        if (hDevice == new IntPtr(-1)) return "Error";

        try {
            ushort svcCount = 0;
            BluetoothGATTGetServices(hDevice, 0, null, out svcCount, 0);
            if (svcCount == 0) return "NoSvc";

            var svcs = new BTH_LE_GATT_SERVICE[svcCount];
            BluetoothGATTGetServices(hDevice, svcCount, svcs, out svcCount, 0);

            var svc = svcs[0];
            ushort charCount = 0;
            BluetoothGATTGetCharacteristics(hDevice, ref svc, 0, null, out charCount, 0);
            if (charCount == 0) return "NoChar";

            var chars = new BTH_LE_GATT_CHARACTERISTIC[charCount];
            BluetoothGATTGetCharacteristics(hDevice, ref svc, charCount, chars, out charCount, 0);

            var c = chars[0];
            ushort req = 0;
            BluetoothGATTGetCharacteristicValue(hDevice, ref c, 0, IntPtr.Zero, out req, 1);
            if (req == 0) return "ReqZero";

            IntPtr buf = Marshal.AllocHGlobal(req);
            try {
                int hr = BluetoothGATTGetCharacteristicValue(hDevice, ref c, req, buf, out req, 1);
                if (hr == 0) return Marshal.ReadByte(buf, 4) + "%";
                return "Err";
            } finally {
                Marshal.FreeHGlobal(buf);
            }
        } finally {
            CloseHandle(hDevice);
        }
    }
}
"@
}

$levels = @([ZmkBatteryComplete]::ReadByMac($MacAddress))

Write-Host "=== CLEAVE HHJP バッテリー残量 ===" -ForegroundColor Cyan
if ($levels.Count -ge 2) {
    Write-Host "Central (親機)    : $($levels[0])"
    Write-Host "Peripheral (子機) : $($levels[1])"
}
elseif ($levels.Count -eq 1) {
    Write-Host "Central (親機)    : $($levels[0])"
}
else {
    Write-Warning "未接続またはスリープ中です。"
}
