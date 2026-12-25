using System;
using System.IO;
using System.Security;
using Microsoft.Win32;

namespace Kablo
{
    internal static class L
    {
        const string Key = @"HKEY_CURRENT_USER\Software\Kablo";
        internal static bool Turkish;

        internal static string Text(string en, string tr) { return Turkish ? tr : en; }

        internal static void Load()
        {
            try { Turkish = (Registry.GetValue(Key, "Language", "en") as string) == "tr"; }
            catch (SecurityException) { }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
        }

        internal static void Toggle()
        {
            Turkish = !Turkish;
            // Language is optional. Restricted accounts can still switch for this session.
            try { Registry.SetValue(Key, "Language", Turkish ? "tr" : "en"); }
            catch (SecurityException) { }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
        }
    }
}
