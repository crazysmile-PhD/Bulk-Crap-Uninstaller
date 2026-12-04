/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Klocman.Native
{
    public static class MsiWrapper
    {
        public enum INSTALLFEATUREATTRIBUTE
        {
            INSTALLFEATUREATTRIBUTE_FAVORLOCAL = 1 << 0,
            INSTALLFEATUREATTRIBUTE_FAVORSOURCE = 1 << 1,
            INSTALLFEATUREATTRIBUTE_FOLLOWPARENT = 1 << 2,
            INSTALLFEATUREATTRIBUTE_FAVORADVERTISE = 1 << 3,
            INSTALLFEATUREATTRIBUTE_DISALLOWADVERTISE = 1 << 4,
            INSTALLFEATUREATTRIBUTE_NOUNSUPPORTEDADVERTISE = 1 << 5
        }

        public enum INSTALLLEVEL
        {
            INSTALLLEVEL_DEFAULT = 0,
            INSTALLLEVEL_MINIMUM = 1,
            INSTALLLEVEL_MAXIMUM = 0xFFFF
        }

        public enum INSTALLLOGATTRIBUTES
        {
            INSTALLLOGATTRIBUTES_APPEND = (1 << 0),
            INSTALLLOGATTRIBUTES_FLUSHEACHLINE = (1 << 1)
        }

        public enum INSTALLLOGMODE
        {
            INSTALLLOGMODE_FATALEXIT = (1 << (0x00 >> 24)),
            INSTALLLOGMODE_ERROR = (1 << (0x01 >> 24)),
            INSTALLLOGMODE_WARNING = (1 << (0x02 >> 24)),
            INSTALLLOGMODE_USER = (1 << (0x03 >> 24)),
            INSTALLLOGMODE_INFO = (1 << (0x04 >> 24)),
            INSTALLLOGMODE_RESOLVESOURCE = (1 << (0x06 >> 24)),
            INSTALLLOGMODE_OUTOFDISKSPACE = (1 << (0x07 >> 24)),
            INSTALLLOGMODE_ACTIONSTART = (1 << (0x08 >> 24)),
            INSTALLLOGMODE_ACTIONDATA = (1 << (0x09 >> 24)),
            INSTALLLOGMODE_COMMONDATA = (1 << (0x0B >> 24)),
            INSTALLLOGMODE_PROPERTYDUMP = (1 << (0x0A >> 24)),
            INSTALLLOGMODE_VERBOSE = (1 << (0x0C >> 24)),
            INSTALLLOGMODE_PROGRESS = (1 << (0x0A >> 24)),
            INSTALLLOGMODE_INITIALIZE = (1 << (0x0C >> 24)),
            INSTALLLOGMODE_TERMINATE = (1 << (0x0D >> 24)),
            INSTALLLOGMODE_SHOWDIALOG = (1 << (0x0E >> 24))
        }






        public enum INSTALLMESSAGE : long
        {
            INSTALLMESSAGE_FATALEXIT = 0x00000000L,
            INSTALLMESSAGE_ERROR = 0x01000000L,
            INSTALLMESSAGE_WARNING = 0x02000000L,
            INSTALLMESSAGE_USER = 0x03000000L,
            INSTALLMESSAGE_INFO = 0x04000000L,
            INSTALLMESSAGE_FILESINUSE = 0x05000000L,
            INSTALLMESSAGE_RESOLVESOURCE = 0x06000000L,
            INSTALLMESSAGE_OUTOFDISKSPACE = 0x07000000L,
            INSTALLMESSAGE_ACTIONSTART = 0x08000000L,
            INSTALLMESSAGE_ACTIONDATA = 0x09000000L,
            INSTALLMESSAGE_PROGRESS = 0x0A000000L,
            INSTALLMESSAGE_COMMONDATA = 0x0B000000L,
            INSTALLMESSAGE_INITIALIZE = 0x0C000000L,
            INSTALLMESSAGE_TERMINATE = 0x0D000000L,
            INSTALLMESSAGE_SHOWDIALOG = 0x0E000000L
        }

        public enum INSTALLMODE
        {
            INSTALLMODE_NOSOURCERESOLUTION = -3,
            INSTALLMODE_NODETECTION = -2,
            INSTALLMODE_EXISTING = -1,
            INSTALLMODE_DEFAULT = 0
        }

        public enum INSTALLSTATE
        {
            INSTALLSTATE_NOTUSED = -7,
            INSTALLSTATE_BADCONFIG = -6,
            INSTALLSTATE_INCOMPLETE = -5,
            INSTALLSTATE_SOURCEABSENT = -4,
            INSTALLSTATE_MOREDATA = -3,
            INSTALLSTATE_INVALIDARG = -2,
            INSTALLSTATE_UNKNOWN = -1,
            INSTALLSTATE_BROKEN = 0,
            INSTALLSTATE_ADVERTISED = 1,
            INSTALLSTATE_REMOVED = 1,
            INSTALLSTATE_ABSENT = 2,
            INSTALLSTATE_LOCAL = 3,
            INSTALLSTATE_SOURCE = 4,
            INSTALLSTATE_DEFAULT = 5
        }

        public enum INSTALLTYPE
        {
            INSTALLTYPE_DEFAULT = 0,
            INSTALLTYPE_NETWORK_IMAGE = 1
        }

        public enum INSTALLUILEVEL
        {
            INSTALLUILEVEL_NOCHANGE = 0,
            INSTALLUILEVEL_DEFAULT = 1,
            INSTALLUILEVEL_NONE = 2,
            INSTALLUILEVEL_BASIC = 3,
            INSTALLUILEVEL_REDUCED = 4,
            INSTALLUILEVEL_FULL = 5,
            INSTALLUILEVEL_ENDDIALOG = 0x80,
            INSTALLUILEVEL_PROGRESSONLY = 0x40
        }

        public enum MSICOLINFO
        {
            MSICOLINFO_NAMES = 0,
            MSICOLINFO_TYPES = 1
        }

        public enum MSICONDITION
        {
            MSICONDITION_FALSE = 0,
            MSICONDITION_TRUE = 1,
            MSICONDITION_NONE = 2,
            MSICONDITION_ERROR = 3
        }

        public enum MSICOSTTREE
        {
            MSICOSTTREE_SELFONLY = 0,
            MSICOSTTREE_CHILDREN = 1,
            MSICOSTTREE_PARENTS = 2,
            MSICOSTTREE_RESERVED = 3
        }





        public enum MSIDBSTATE
        {
            MSIDBSTATE_ERROR = -1,
            MSIDBSTATE_READ = 0,
            MSIDBSTATE_WRITE = 1
        }

        public enum MSIMODIFY
        {
            MSIMODIFY_SEEK = -1,
            MSIMODIFY_REFRESH = 0,
            MSIMODIFY_INSERT = 1,
            MSIMODIFY_UPDATE = 2,
            MSIMODIFY_ASSIGN = 3,
            MSIMODIFY_REPLACE = 4,
            MSIMODIFY_MERGE = 5,
            MSIMODIFY_DELETE = 6,
            MSIMODIFY_INSERT_TEMPORARY = 7,
            MSIMODIFY_VALIDATE = 8,
            MSIMODIFY_VALIDATE_NEW = 9,
            MSIMODIFY_VALIDATE_FIELD = 10,
            MSIMODIFY_VALIDATE_DELETE = 11
        }

        public enum REINSTALLMODE
        {
            REINSTALLMODE_REPAIR = 0x00000001,
            REINSTALLMODE_FILEMISSING = 0x00000002,
            REINSTALLMODE_FILEOLDERVERSION = 0x00000004,
            REINSTALLMODE_FILEEQUALVERSION = 0x00000008,
            REINSTALLMODE_FILEEXACT = 0x00000010,
            REINSTALLMODE_FILEVERIFY = 0x00000020,
            REINSTALLMODE_FILEREPLACE = 0x00000040,
            REINSTALLMODE_MACHINEDATA = 0x00000080,
            REINSTALLMODE_USERDATA = 0x00000100,
            REINSTALLMODE_SHORTCUT = 0x00000200,
            REINSTALLMODE_PACKAGE = 0x00000400
        }

        public enum USERINFOSTATE
        {
            USERINFOSTATE_MOREDATA = -3,
            USERINFOSTATE_INVALIDARG = -2,
            USERINFOSTATE_UNKNOWN = -1,
            USERINFOSTATE_ABSENT = 0,
            USERINFOSTATE_PRESENT = 1
        }





        [Flags]
        public enum MSIINSTALLCONTEXT : uint
        {



            MSIINSTALLCONTEXT_FIRSTVISIBLE = 0,




            MSIINSTALLCONTEXT_NONE = 0,




            MSIINSTALLCONTEXT_USERMANAGED = 0x1,




            MSIINSTALLCONTEXT_USERUNMANAGED = 0x2,




            MSIINSTALLCONTEXT_MACHINE = 0x4,




            MSIINSTALLCONTEXT_ALL = MSIINSTALLCONTEXT_USERMANAGED | MSIINSTALLCONTEXT_USERUNMANAGED | MSIINSTALLCONTEXT_MACHINE,




            MSIINSTALLCONTEXT_ALLUSERMANAGED = 0x8,
        }

        public const int MAX_FEATURE_CHARS = 38;

        public const string MSIDBOPEN_READONLY = "0";
        public const string MSIDBOPEN_TRANSACT = "1";
        public const string MSIDBOPEN_DIRECT = "2";
        public const string MSIDBOPEN_CREATE = "3";
        public const string MSIDBOPEN_CREATEDIRECT = "4";









        [DllImport("msi", CharSet = CharSet.Auto)]

        public static extern INSTALLUILEVEL MsiSetInternalUI(INSTALLUILEVEL dwUILevel, ref IntPtr winhandle);




        [DllImport("msi", CharSet = CharSet.Auto)]
        public static extern int MsiEnableLog(
            int dwLogMode,
            string szLogFile,
            int dwLogAttributes);


        [DllImport("msi", CharSet = CharSet.Auto)]
        public static extern INSTALLSTATE MsiQueryProductState(
            string szProduct);


        [DllImport("msi", CharSet = CharSet.Auto)]
        public static extern int MsiGetProductInfo(
            string szProduct,
            string szAttribute,
            string lpValueBuf,
            ref int len);


        [DllImport("msi", CharSet = CharSet.Auto)]
        public static extern int MsiInstallProduct(
            string szPackagePath,
            string szCommandLine);


        [DllImport("msi", CharSet = CharSet.Auto)]
        public static extern int MsiConfigureProduct(
            string szProduct,
            int iInstallLevel,
            INSTALLSTATE eInstallState);

        [DllImport("msi", CharSet = CharSet.Auto)]
        public static extern int MsiReinstallProduct(
            string szProduct,
            int szReinstallMode);

        [DllImport("msi", CharSet = CharSet.Auto)]
        public static extern int MsiGetProductCode(
            string szComponent,
            [Out] StringBuilder lpBuf39);

        [DllImport("msi", CharSet = CharSet.Auto)]
        public static extern USERINFOSTATE MsiGetUserInfo(
            string szProduct,
            string UserNameBuf,
            ref int UserNameBufLen,
            string OrgNameBuf,
            ref int OrgNameBufLen,
            string SerialBuf,
            ref int SerialBufLen);

        [DllImport("msi", CharSet = CharSet.Auto)]
        public static extern int MsiCollectUserInfo(
            string szProduct);











        [DllImport("msi", CharSet = CharSet.Auto)]
        public static extern int MsiOpenDatabase(string dbpath, string persist,
            ref IntPtr msihandle);




        [DllImport("msi", CharSet = CharSet.Auto)]
        public static extern int MsiDatabaseImport(IntPtr msihandle,
            string FolderPath,
            string FileName);



        [DllImport("msi", CharSet = CharSet.Auto)]
        public static extern int MsiDatabaseExport(IntPtr msihandle,
            string TableName,
            string FolderPath,
            string FileName);



        [DllImport("msi", CharSet = CharSet.Auto)]
        public static extern int MsiDatabaseMerge(IntPtr msihandle,
            IntPtr msihandle2,
            string TableName);



        [DllImport("msi")]
        public static extern int MsiDatabaseCommit(IntPtr msihandle);



        [DllImport("msi")]
        public static extern MSIDBSTATE MsiGetDatabaseState(IntPtr msihandle);










        [DllImport("msi")]
        public static extern int MsiDatabaseOpenView(IntPtr handle, string query,
            ref IntPtr viewhandle);





        [DllImport("msi")]
        public static extern int MsiViewExecute(IntPtr viewhandle, IntPtr
            recordhandle);






        [DllImport("msi")]
        public static extern int MsiViewFetch(IntPtr viewhandle, ref IntPtr
            recordhandle);





        [DllImport("msi")]
        public static extern int MsiViewModify(IntPtr viewhandle, MSIMODIFY eModifyMode,
            IntPtr recordhandle);



        [DllImport("msi")]
        public static extern int MsiViewGetColumnInfo(IntPtr viewhandle, MSICOLINFO eColumnInfo,

            ref IntPtr recordhandle);

        [DllImport("msi")]
        public static extern int MsiCloseHandle(IntPtr handle);





        [DllImport("msi")]
        public static extern int MsiViewClose(IntPtr viewhandle);







        [DllImport("msi", CharSet = CharSet.Auto)]
        public static extern int MsiDatabaseGetPrimaryKeys(IntPtr msihandle,
            string szTableName,
            ref IntPtr recordhandle);









        [DllImport("msi")]
        public static extern IntPtr MsiCreateRecord(
            int Params);




        [DllImport("msi")]
        public static extern bool MsiRecordIsNull(IntPtr recordhandle,
            int Field);







        [DllImport("msi")]
        public static extern int MsiRecordDataSize(IntPtr recordhandle,
            int Field);




        [DllImport("msi")]
        public static extern int MsiRecordSetInteger(IntPtr recordhandle,
            int Field,
            int Value);





        [DllImport("msi", CharSet = CharSet.Auto)]
        public static extern int MsiRecordSetString(IntPtr recordhandle,
            int Field,
            string Value);





        [DllImport("msi")]
        public static extern int MsiRecordGetInteger(IntPtr recordhandle,
            int Field);








        [DllImport("msi", CharSet = CharSet.Auto)]
        public static extern int MsiRecordGetString(IntPtr recordhandle,
            int Field,
            string ValueBuf,
            ref int len);



        [DllImport("msi")]
        public static extern int MsiRecordGetFieldCount(IntPtr recordhandle);






        [DllImport("msi", CharSet = CharSet.Auto)]
        public static extern int MsiRecordSetStream(IntPtr recordhandle,
            int Field,
            string FilePath);





        [DllImport("msi", CharSet = CharSet.Auto)]
        public static extern int MsiRecordReadStream(IntPtr recordhandle,
            int Field,
            string DataBuf,
            ref int len);


        [DllImport("msi")]
        public static extern int MsiRecordClearData(IntPtr recordhandle);

        [DllImport("msi.dll", CharSet = CharSet.Unicode)]
        public static extern int MsiGetProductInfo(string product, string property, [Out] StringBuilder valueBuf,
            ref int len);

        [DllImport("msi.dll", SetLastError = true)]
        public static extern int MsiEnumProducts(int iProductIndex, StringBuilder lpProductBuf);



        [DllImport("msi")]
        public static extern int MsiGetFileSignatureInformation([In] string szSignedObjectPath, [In] uint dwFlags,
            out IntPtr ppcCertContext, [Out] byte[] pbHashData, ref uint pcbHashData);

        [DllImport("msi.dll", CharSet = CharSet.Unicode)]

        public static extern int MsiEnumComponents(int iComponentIndex, StringBuilder lpComponentBuf);

        [DllImport("msi.dll", CharSet = CharSet.Unicode)]
        public static extern INSTALLSTATE MsiGetComponentPath(string szProduct, string szComponent, StringBuilder lpPathBuf, ref int pcchPathBuf);

        [DllImport("msi.dll", CharSet = CharSet.Unicode)]
        public static extern int MsiQueryComponentState(string szProductCode, string szUserSid, [MarshalAs(UnmanagedType.I4)] MSIINSTALLCONTEXT dwContext, string szComponent, out INSTALLSTATE pdwState);

        public sealed class INSTALLPROPERTY
        {

            public static INSTALLPROPERTY PACKAGENAME = new("PackageName");
            public static INSTALLPROPERTY TRANSFORMS = new("Transforms");
            public static INSTALLPROPERTY LANGUAGE = new("Language");
            public static INSTALLPROPERTY PRODUCTNAME = new("ProductName");
            public static INSTALLPROPERTY ASSIGNMENTTYPE = new("AssignmentType");
            public static INSTALLPROPERTY PACKAGECODE = new("PackageCode");
            public static INSTALLPROPERTY VERSION = new("Version");
            public static INSTALLPROPERTY PRODUCTICON = new("ProductIcon");

            public static INSTALLPROPERTY INSTALLEDPRODUCTNAME = new("InstalledProductName");
            public static INSTALLPROPERTY VERSIONSTRING = new("VersionString");
            public static INSTALLPROPERTY HELPLINK = new("HelpLink");
            public static INSTALLPROPERTY HELPTELEPHONE = new("HelpTelephone");
            public static INSTALLPROPERTY INSTALLLOCATION = new("InstallLocation");
            public static INSTALLPROPERTY INSTALLSOURCE = new("InstallSource");
            public static INSTALLPROPERTY INSTALLDATE = new("InstallDate");
            public static INSTALLPROPERTY PUBLISHER = new("Publisher");
            public static INSTALLPROPERTY LOCALPACKAGE = new("LocalPackage");
            public static INSTALLPROPERTY URLINFOABOUT = new("URLInfoAbout");
            public static INSTALLPROPERTY URLUPDATEINFO = new("URLUpdateInfo");
            public static INSTALLPROPERTY VERSIONMINOR = new("VersionMinor");
            public static INSTALLPROPERTY VERSIONMAJOR = new("VersionMajor");

            private INSTALLPROPERTY(string name)
            {
                PropertyName = name;
            }

            public string PropertyName { get; }

            public override string ToString()
            {
                return PropertyName;
            }
        }
    }
}