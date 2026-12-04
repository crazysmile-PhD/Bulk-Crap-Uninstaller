/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Klocman.IO
{
    /// <summary>
    ///     Based on http://www.codeproject.com/Articles/38205/Creating-System-Restore-Points-using-PInvoke
    ///     Updated for new Windows versions
    /// </summary>
    public static class SysRestore
    {

        public enum RestoreType
        {
            ApplicationInstall = 0,
            ApplicationUninstall = 1,
            ModifySettings = 12,
            CancelledOperation = 13,
            Restore = 6,
            Checkpoint = 7,
            DeviceDriverInstall = 10,
            FirstRun = 11,
            BackupRecovery = 14
        }

        private const short AccessibilitySetting = 3;
        private const short ApplicationRun = 5;

        private const short BeginNestedSystemChange = 102;

        private const short BeginSystemChange = 100;
        private const short DesktopSetting = 2;
        private const short EndNestedSystemChange = 103;
        private const short EndSystemChange = 101;
        private const short MaxDesc = 64;
        private const short MaxDescW = 256;
        private const short OeSetting = 4;
        private const short WindowsBoot = 9;
        private const short WindowsShutdown = 8;








        public static int CancelRestore(long lSeqNum)
        {
            return EndOrCancelRestore(lSeqNum, RestoreType.CancelledOperation);
        }




        public static int EndRestore(long lSeqNum)
        {
            return EndOrCancelRestore(lSeqNum, RestoreType.ApplicationUninstall);
        }

        private static int EndOrCancelRestore(long lSeqNum, RestoreType cancelType)
        {
            var rpInfo = new RestorePointInfo
            {
                dwEventType = EndSystemChange,
                dwRestorePtType = (int)cancelType,
                llSequenceNumber = lSeqNum
            };
            STATEMGRSTATUS rpStatus;

            if (!SysRestoreAvailable())
                return -1;

            try
            {
                var result = SRSetRestorePointW(ref rpInfo, out rpStatus);
                if (!result)
                {
                    var error = Marshal.GetLastWin32Error();
                    throw new Exception($"SRSetRestorePointW failed with error code: {error}");
                }
            }
            catch (Exception ex)
            {
                LogError("EndOrCancelRestore failed", ex);
                return -1;
            }

            return rpStatus.nStatus;
        }














        public static int StartRestore(string strDescription, out long lSeqNum, int creationFrequency = -1)
        {
            if (strDescription == null) throw new ArgumentNullException(nameof(strDescription));

            lSeqNum = 0;
            if (!SysRestoreAvailable())
                return -1;

            if (creationFrequency >= 0)
            {
                try
                {
                    using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore", true);
                    if (key == null)
                        throw new InvalidOperationException("SystemRestore registry key not found.");
                    key.SetValue("SystemRestorePointCreationFrequency", creationFrequency, RegistryValueKind.DWord);
                }
                catch (Exception ex)
                {
                    LogError("Failed to set SystemRestorePointCreationFrequency", ex);
                }
            }


            if (strDescription.Length > MaxDescW)
                strDescription = strDescription.Substring(0, MaxDescW);

            var rpInfo = new RestorePointInfo
            {
                dwEventType = BeginSystemChange,
                dwRestorePtType = (int)RestoreType.ApplicationUninstall,
                llSequenceNumber = 0,
                szDescription = strDescription
            };
            STATEMGRSTATUS rpStatus;

            try
            {
                bool result = SRSetRestorePointW(ref rpInfo, out rpStatus);
                if (!result)
                {
                    var error = Marshal.GetLastWin32Error();
                    throw new Exception($"SRSetRestorePointW failed with error code: {error}");
                }
            }
            catch (Exception ex)
            {
                LogError("StartRestore failed", ex);
                return -1;
            }

            lSeqNum = rpStatus.llSequenceNumber;
            return rpStatus.nStatus;
        }




        public static bool SysRestoreAvailable()
        {
            try
            {

                using var searcher = new ManagementObjectSearcher("root\\default", "SELECT * FROM SystemRestore");
                using var results = searcher.Get();
                foreach (ManagementObject _ in results)
                {

                    return true;
                }
            }
            catch (Exception ex)
            {
                LogError("System Restore check failed", ex);
            }
            return false;
        }

        private static void LogError(string message, Exception ex = null)
        {
            Console.WriteLine($@"{message}{(ex != null ? ": " + ex : string.Empty)}");
        }

        [DllImport("srclient.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SRSetRestorePointW(ref RestorePointInfo pRestorePtSpec,
            out STATEMGRSTATUS pSMgrStatus);




        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct RestorePointInfo
        {
            public int dwEventType;
            public int dwRestorePtType;
            public long llSequenceNumber;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = MaxDescW + 1)] public string szDescription;


        }




        [StructLayout(LayoutKind.Sequential)]
        private struct STATEMGRSTATUS
        {
            public int nStatus;
            public long llSequenceNumber;
        }
    }
}