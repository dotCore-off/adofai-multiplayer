using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace TournoiDelom.Game
{
    /// <summary>
    /// Steam considère le jeu comme ouvert tant qu'un programme issu du jeu tourne encore, même lancé indirectement.
    /// Tout ce que le mod ouvre passe donc par ici, et plus rien ne doit naître du jeu pendant qu'il se ferme.
    /// </summary>
    internal static class OutsideSteam
    {
        /// <summary>Lance un programme comme si l'utilisateur l'avait ouvert depuis le bureau : il n'appartient pas au jeu.</summary>
        public static void Start(string program, string arguments = "")
        {
            IntPtr parent = IntPtr.Zero, token = IntPtr.Zero, environment = IntPtr.Zero, attributes = IntPtr.Zero, value = IntPtr.Zero;
            bool initialized = false;
            try
            {
                GetWindowThreadProcessId(GetShellWindow(), out int explorer);
                parent = OpenProcess(ProcessCreateProcess | ProcessQueryLimitedInformation, false, explorer);
                Check(parent != IntPtr.Zero);
                // L'environnement du bureau, sans les variables par lesquelles Steam reconnaît ses jeux.
                Check(OpenProcessToken(parent, TokenQuery | TokenDuplicate, out token));
                Check(CreateEnvironmentBlock(out environment, token, false));

                var size = IntPtr.Zero;
                InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref size); // donne seulement la taille
                attributes = Marshal.AllocHGlobal(size);
                initialized = InitializeProcThreadAttributeList(attributes, 1, 0, ref size);
                Check(initialized);
                value = Marshal.AllocHGlobal(IntPtr.Size);
                Marshal.WriteIntPtr(value, parent);
                Check(UpdateProcThreadAttribute(attributes, 0, (IntPtr)AttributeParentProcess, value, (IntPtr)IntPtr.Size, IntPtr.Zero, IntPtr.Zero));

                var startup = new StartupInfoEx { Size = Marshal.SizeOf(typeof(StartupInfoEx)), Attributes = attributes };
                var command = new StringBuilder("\"" + program + "\" " + arguments);
                Check(CreateProcess(program, command, IntPtr.Zero, IntPtr.Zero, false, ExtendedStartupInfoPresent | CreateUnicodeEnvironment,
                    environment, Path.GetDirectoryName(program), ref startup, out var created));
                CloseHandle(created.Thread);
                CloseHandle(created.Process);
            }
            finally
            {
                if (initialized) DeleteProcThreadAttributeList(attributes);
                Marshal.FreeHGlobal(attributes);
                Marshal.FreeHGlobal(value);
                if (environment != IntPtr.Zero) DestroyEnvironmentBlock(environment);
                if (token != IntPtr.Zero) CloseHandle(token);
                if (parent != IntPtr.Zero) CloseHandle(parent);
            }
        }

        /// <summary>Ouvre une adresse dans le navigateur habituel.</summary>
        public static void OpenUrl(string url) =>
            Start(Path.Combine(Environment.SystemDirectory, "rundll32.exe"), "url.dll,FileProtocolHandler " + url);

        /// <summary>
        /// Quand le jeu se ferme, le gestionnaire de plantages d'Unity se relance pour quelques millisecondes. Si Steam voit passer
        /// ce processus, il peut rester bloqué dessus. L'arrêter avant évite cette relance ; le jeu n'en a plus besoin à ce stade.
        /// </summary>
        public static void StopCrashHandler()
        {
            int game;
            using (var current = Process.GetCurrentProcess()) game = current.Id;
            foreach (int id in Children(game, "UnityCrashHandler"))
            {
                var handler = OpenProcess(ProcessTerminate, false, id);
                if (handler == IntPtr.Zero) continue;
                TerminateProcess(handler, 0);
                CloseHandle(handler);
            }
        }

        private static List<int> Children(int parent, string name)
        {
            var found = new List<int>();
            var snapshot = CreateToolhelp32Snapshot(SnapProcess, 0);
            if (snapshot == InvalidHandle) return found;
            var entry = new ProcessEntry { Size = Marshal.SizeOf(typeof(ProcessEntry)) };
            for (bool more = Process32First(snapshot, ref entry); more; more = Process32Next(snapshot, ref entry))
                if (entry.ParentId == parent && entry.File.StartsWith(name, StringComparison.OrdinalIgnoreCase)) found.Add(entry.Id);
            CloseHandle(snapshot);
            return found;
        }

        private static void Check(bool success)
        {
            if (!success) throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        // ---- Windows ----

        private const int ProcessTerminate = 0x1, ProcessCreateProcess = 0x80, ProcessQueryLimitedInformation = 0x1000;
        private const int TokenDuplicate = 0x2, TokenQuery = 0x8;
        private const int AttributeParentProcess = 0x20000;
        private const int CreateUnicodeEnvironment = 0x400, ExtendedStartupInfoPresent = 0x80000;
        private const int SnapProcess = 0x2;
        private static readonly IntPtr InvalidHandle = new IntPtr(-1);

        [StructLayout(LayoutKind.Sequential)]
        private struct StartupInfoEx
        {
            public int Size;
            public IntPtr Reserved, Desktop, Title;
            public int X, Y, Width, Height, CharsX, CharsY, Fill, Flags;
            public short Show, Reserved2Size;
            public IntPtr Reserved2, Input, Output, Error, Attributes;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ProcessInformation
        {
            public IntPtr Process, Thread;
            public int ProcessId, ThreadId;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct ProcessEntry
        {
            public int Size, Usage, Id;
            public IntPtr Heap;
            public int Module, Threads, ParentId, Priority, Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string File;
        }

        [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] private static extern int GetWindowThreadProcessId(IntPtr window, out int process);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(int access, bool inherit, int id);
        [DllImport("kernel32.dll")] private static extern bool TerminateProcess(IntPtr process, int exitCode);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
        [DllImport("advapi32.dll", SetLastError = true)] private static extern bool OpenProcessToken(IntPtr process, int access, out IntPtr token);
        [DllImport("userenv.dll", SetLastError = true)] private static extern bool CreateEnvironmentBlock(out IntPtr environment, IntPtr token, bool inherit);
        [DllImport("userenv.dll")] private static extern bool DestroyEnvironmentBlock(IntPtr environment);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, int flags, ref IntPtr size);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool UpdateProcThreadAttribute(IntPtr list, int flags, IntPtr attribute, IntPtr value, IntPtr size, IntPtr previous, IntPtr returned);
        [DllImport("kernel32.dll")] private static extern void DeleteProcThreadAttributeList(IntPtr list);
        [DllImport("kernel32.dll", EntryPoint = "CreateProcessW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CreateProcess(string program, StringBuilder command, IntPtr processSecurity, IntPtr threadSecurity, bool inherit,
            int flags, IntPtr environment, string folder, ref StartupInfoEx startup, out ProcessInformation created);
        [DllImport("kernel32.dll")] private static extern IntPtr CreateToolhelp32Snapshot(int flags, int process);
        [DllImport("kernel32.dll", EntryPoint = "Process32FirstW", CharSet = CharSet.Unicode)] private static extern bool Process32First(IntPtr snapshot, ref ProcessEntry entry);
        [DllImport("kernel32.dll", EntryPoint = "Process32NextW", CharSet = CharSet.Unicode)] private static extern bool Process32Next(IntPtr snapshot, ref ProcessEntry entry);
    }
}
