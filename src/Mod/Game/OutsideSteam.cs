using System;
using System.Runtime.InteropServices;

namespace TournoiDelom.Game
{
    /// <summary>
    /// Ouvre un programme sans qu'il appartienne au jeu : c'est le bureau de Windows qui le lance, à notre demande.
    /// Steam considère le jeu comme ouvert tant qu'un programme issu du jeu tourne, et Edge reste en arrière-plan une fois sa fenêtre
    /// fermée. Le lancer d'ici en déclarant un autre parent ne suffit pas : l'overlay de Steam intercepte toute création de processus
    /// dans le jeu, s'ajoute au programme et lui redonne l'environnement du jeu.
    /// </summary>
    internal static class OutsideSteam
    {
        /// <param name="program">Programme, ou adresse à ouvrir dans le navigateur habituel.</param>
        public static void Start(string program, string arguments = "")
        {
            int initialized = CoInitializeEx(IntPtr.Zero, 2);
            IntPtr windows = IntPtr.Zero, desktop = IntPtr.Zero, provider = IntPtr.Zero, browser = IntPtr.Zero, view = IntPtr.Zero,
                folder = IntPtr.Zero, dual = IntPtr.Zero, application = IntPtr.Zero, shell = IntPtr.Zero, file = IntPtr.Zero;
            IntPtr empty = Marshal.AllocCoTaskMem(VariantSize), text = Marshal.AllocCoTaskMem(VariantSize);
            try
            {
                for (int i = 0; i < VariantSize; i++)
                {
                    Marshal.WriteByte(empty, i, 0);
                    Marshal.WriteByte(text, i, 0);
                }
                // La fenêtre du bureau, puis l'objet « Shell.Application » qui vit dans son processus.
                Check(CoCreateInstance(ref ShellWindows, IntPtr.Zero, LocalServer, ref IShellWindows, out windows));
                Check(Method<FindWindow>(windows, 15)(windows, empty, empty, DesktopWindow, out _, NeedObject, out desktop));
                provider = Query(desktop, IServiceProvider);
                Check(Method<QueryService>(provider, 3)(provider, ref TopLevelBrowser, ref IShellBrowser, out browser));
                Check(Method<GetObject>(browser, 15)(browser, out view));
                Check(Method<GetItem>(view, 15)(view, 0, ref IDispatch, out folder));
                dual = Query(folder, IShellFolderViewDual);
                Check(Method<GetObject>(dual, 7)(dual, out application));
                shell = Query(application, IShellDispatch2);

                GetWindowThreadProcessId(GetShellWindow(), out int explorer);
                AllowSetForegroundWindow(explorer); // sinon la fenêtre s'ouvrirait derrière le jeu
                file = Marshal.StringToBSTR(program);
                Marshal.WriteInt16(text, 8); // VT_BSTR
                Marshal.WriteIntPtr(text, 8, Marshal.StringToBSTR(arguments));
                Check(Method<ShellExecute>(shell, 31)(shell, file, text, empty, empty, empty));
            }
            finally
            {
                foreach (var pointer in new[] { shell, application, dual, folder, view, browser, provider, desktop, windows })
                    if (pointer != IntPtr.Zero) Marshal.Release(pointer);
                Marshal.FreeBSTR(Marshal.ReadIntPtr(text, 8));
                Marshal.FreeBSTR(file);
                Marshal.FreeCoTaskMem(empty);
                Marshal.FreeCoTaskMem(text);
                if (initialized >= 0) CoUninitialize();
            }
        }

        // Appels directs aux interfaces du bureau, par leur rang dans la table des méthodes : Mono ne sait pas s'en servir autrement.

        private static T Method<T>(IntPtr target, int index) where T : Delegate =>
            Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(target), index * IntPtr.Size));

        private static IntPtr Query(IntPtr target, Guid type)
        {
            Check(Marshal.QueryInterface(target, ref type, out var found));
            return found;
        }

        private static void Check(int result)
        {
            if (result != 0) throw new InvalidOperationException("The Windows desktop did not answer (0x" + result.ToString("X8") + ").");
        }

        private const int VariantSize = 24, LocalServer = 4, DesktopWindow = 8, NeedObject = 1;
        private static Guid ShellWindows = new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39"), IShellWindows = new Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85"),
            IServiceProvider = new Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), TopLevelBrowser = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837"),
            IShellBrowser = new Guid("000214E2-0000-0000-C000-000000000046"), IDispatch = new Guid("00020400-0000-0000-C000-000000000046"),
            IShellFolderViewDual = new Guid("E7A1AF80-4D96-11CF-960C-0080C7F4EE85"), IShellDispatch2 = new Guid("A4C6892C-3BA9-11D2-9DEA-00C04FB16162");

        private delegate int FindWindow(IntPtr self, IntPtr location, IntPtr root, int kind, out int window, int options, out IntPtr found);
        private delegate int QueryService(IntPtr self, ref Guid service, ref Guid type, out IntPtr found);
        private delegate int GetObject(IntPtr self, out IntPtr found);
        private delegate int GetItem(IntPtr self, int item, ref Guid type, out IntPtr found);
        /// <summary>Les quatre VARIANT sont passés par valeur, ce qui revient à leur adresse en 64 bits.</summary>
        private delegate int ShellExecute(IntPtr self, IntPtr file, IntPtr arguments, IntPtr folder, IntPtr verb, IntPtr show);

        [DllImport("ole32.dll")] private static extern int CoInitializeEx(IntPtr reserved, int model);
        [DllImport("ole32.dll")] private static extern void CoUninitialize();
        [DllImport("ole32.dll")] private static extern int CoCreateInstance(ref Guid type, IntPtr outer, int context, ref Guid wanted, out IntPtr created);
        [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] private static extern int GetWindowThreadProcessId(IntPtr window, out int process);
        [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int process);
    }
}
