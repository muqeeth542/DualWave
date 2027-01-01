using System.Runtime.InteropServices;

namespace DualWave.App;

// Correlate the render endpoint and Bluetooth service by PnP container, never by friendly name.
public static class BluetoothBattery
{
    [StructLayout(LayoutKind.Sequential)]
    private readonly struct PropertyKey(Guid format, uint id)
    {
        public readonly Guid Format = format;
        public readonly uint Id = id;
    }

    private static readonly PropertyKey Container = new(new Guid("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C"), 2);
    private static readonly PropertyKey Charge = new(new Guid("104EA319-6EE2-4701-BD47-8DDBF425BBE5"), 2);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_ID_List_SizeW(out uint size, string filter, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_ID_ListW(string filter, [Out] char[] ids, uint length, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Locate_DevNodeW(out uint node, string id, uint flags);
    [DllImport("cfgmgr32.dll")]
    private static extern int CM_Get_DevNode_PropertyW(uint node, in PropertyKey key, out uint type,
        [Out] byte[] data, ref uint length, uint flags);

    private static Guid? GetContainer(uint node)
    {
        uint length = 16;
        byte[] data = new byte[length];
        return CM_Get_DevNode_PropertyW(node, Container, out var type, data, ref length, 0) == 0 &&
               type == 13 && length == 16 && new Guid(data) != Guid.Empty ? new Guid(data) : null;
    }

    public static Dictionary<string, int> Read(IEnumerable<string> endpoints)
    {
        var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var levels = new Dictionary<Guid, int>();
        const uint presentEnumerator = 0x101;
        foreach (var bus in new[] { "BTHENUM", "BTHLEDEVICE", "BTHLE" })
        {
            if (CM_Get_Device_ID_List_SizeW(out var length, bus, presentEnumerator) != 0 || length is 0 or > 1048576) continue;
            var ids = new char[length];
            if (CM_Get_Device_ID_ListW(bus, ids, length, presentEnumerator) != 0) continue;
            foreach (string id in new string(ids).Split('\0', StringSplitOptions.RemoveEmptyEntries))
            {
                if (CM_Locate_DevNodeW(out var node, id, 0) != 0) continue;
                uint size = 1;
                var value = new byte[1];
                if (CM_Get_DevNode_PropertyW(node, Charge, out var type, value, ref size, 0) == 0 &&
                    type == 3 && size == 1 && value[0] <= 100 && GetContainer(node) is Guid guid)
                    levels[guid] = value[0];
            }
        }
        foreach (var id in endpoints)
        {
            if (CM_Locate_DevNodeW(out var node, @"SWD\MMDEVAPI\" + id, 0) == 0 &&
                GetContainer(node) is Guid guid && levels.TryGetValue(guid, out int value))
                result[id] = value;
        }
        return result;
    }
}
