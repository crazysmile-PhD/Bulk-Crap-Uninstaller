/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.IO;
using System.Windows.Forms;
using BulkCrapUninstaller.Properties;
using Klocman.Forms;
using Klocman.IO;
using Microsoft.UI.Xaml;

namespace BulkCrapUninstaller.Functions.Tools
{
    internal static class SystemRestore
    {



        private static long _currentRestoreId = long.MinValue;








        public static bool BeginSysRestore(int count, bool displayMessage = true, Form owner = null)
        {
            if (!SysRestore.SysRestoreAvailable()) return false;


            if (_currentRestoreId != long.MinValue) return true;

            switch (displayMessage ? MessageBoxes.SysRestoreBeginQuestion() : MessageBoxes.PressedButton.Yes)
            {
                case MessageBoxes.PressedButton.Yes:
                    var error = LoadingDialog.ShowDialog(owner, Localisable.LoadingDialogTitleCreatingRestorePoint, x =>
                    {
                        EndSysRestore();

                        var result = SysRestore.StartRestore(MessageBoxes.GetSystemRestoreDescription(count), out _currentRestoreId, 3);
                        if (result < 0)
                            throw new IOException(Localisable.SysRestoreGenericError);
                    });

                    return error == null ||
                           MessageBoxes.SysRestoreContinueAfterError(error.Message) ==
                           MessageBoxes.PressedButton.Yes;

                default:
                case MessageBoxes.PressedButton.No:
                case MessageBoxes.PressedButton.Cancel:
                    return false;
            }
        }




        public static void CancelSysRestore()
        {
            try
            {
                if (_currentRestoreId != long.MinValue)
                    SysRestore.CancelRestore(_currentRestoreId);
            }
            catch (Exception ex) { Console.WriteLine(ex); }
            finally { _currentRestoreId = long.MinValue; }
        }

        public static void EndSysRestore()
        {
            try
            {
                if (_currentRestoreId != long.MinValue)
                    SysRestore.EndRestore(_currentRestoreId);
            }
            catch (Exception ex) { Console.WriteLine(ex); }
            finally { _currentRestoreId = long.MinValue; }
        }
    }
}