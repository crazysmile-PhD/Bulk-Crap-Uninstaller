using System;

namespace PortableSettingsProvider
{
    public class U3SettingsProvider : PortableSettingsProvider
    {
        private const string U3APPDATAPATH = "U3_APP_DATA_PATH";

        public override string GetAppSettingsPath()
        {

            try
            {
                return Environment.GetEnvironmentVariable(U3APPDATAPATH);
            }
            catch (Exception)
            {


                return base.GetAppSettingsPath();
            }
        }
    }
}
