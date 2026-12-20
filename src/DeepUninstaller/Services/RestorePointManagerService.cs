using System.Management;
using System.Runtime.InteropServices;
using DeepUninstaller.Models;

namespace DeepUninstaller.Services;

public sealed class RestorePointManagerService
{
    [DllImport("srclient.dll", SetLastError = true)]
    private static extern int SRRemoveRestorePoint(uint dwRPNum);

    public async Task<List<RestorePointItem>> GetRestorePointsAsync()
    {
        return await Task.Run(() =>
        {
            var list = new List<RestorePointItem>();
            try
            {
                var scope = new ManagementScope(@"\\localhost\root\default");
                scope.Connect();
                using var searcher = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT SequenceNumber, Description, CreationTime, RestorePointType FROM SystemRestore"));
                foreach (ManagementObject obj in searcher.Get())
                {
                    uint seq = Convert.ToUInt32(obj["SequenceNumber"]);
                    string desc = obj["Description"]?.ToString() ?? "System Checkpoint";
                    string rawTime = obj["CreationTime"]?.ToString() ?? string.Empty;
                    uint rpType = obj["RestorePointType"] is not null ? Convert.ToUInt32(obj["RestorePointType"]) : 0;

                    string formattedTime = rawTime;
                    try
                    {
                        if (!string.IsNullOrEmpty(rawTime))
                            formattedTime = ManagementDateTimeConverter.ToDateTime(rawTime).ToString("yyyy-MM-dd HH:mm");
                    }
                    catch { }

                    string typeLabel = rpType switch
                    {
                        0 => "Application Install",
                        1 => "Application Uninstall",
                        10 => "Device Driver / App",
                        12 => "Modify Settings",
                        _ => "System Checkpoint"
                    };

                    list.Add(new RestorePointItem
                    {
                        SequenceNumber = seq,
                        Description = desc,
                        CreationTimeDisplay = formattedTime,
                        RestoreType = typeLabel
                    });
                }
            }
            catch { }

            return list.OrderByDescending(x => x.SequenceNumber).ToList();
        });
    }

    public bool DeleteRestorePoint(uint sequenceNumber)
    {
        try
        {
            return SRRemoveRestorePoint(sequenceNumber) == 0;
        }
        catch
        {
            return false;
        }
    }
}
