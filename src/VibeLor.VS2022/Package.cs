using System;
using System.ComponentModel.Design;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using VibeLor.Core;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Task = System.Threading.Tasks.Task;

namespace VibeLor.VS2022
{
    [PackageRegistration(UseManagedResourcesOnly = true, AllowsBackgroundLoading = true)]
    [InstalledProductRegistration("VibeLor", "Vibe code A-Z trong Visual Studio 2022 với API OpenAI-compatible (Qwen 3.8 / gateway nội bộ).", "1.2.25")]
    [ProvideMenuResource("Menus.ctmenu", 1)]
    [ProvideToolWindow(typeof(ChatToolWindow), Style = VsDockStyle.Tabbed, Window = EnvDTE.Constants.vsWindowKindSolutionExplorer)]
    [ProvideAutoLoad(UIContextGuids80.NoSolution, PackageAutoLoadFlags.BackgroundLoad)]
    [ProvideAutoLoad(UIContextGuids80.SolutionExists, PackageAutoLoadFlags.BackgroundLoad)]
    [Guid(Guids.PackageGuidString)]
    public sealed class VibeLorPackage : AsyncPackage
    {
        internal static VibeLorPackage Instance { get; private set; }
        internal Storage Storage { get; private set; }
        internal AiSettings Settings { get; private set; }
        internal VsHost Host { get; private set; }
        internal ChatControl Chat { get; set; }

        // KHÔNG để exception thoát khỏi InitializeAsync: bất kỳ lỗi nào ở đây (settings
        // hỏng, DPAPI, thư mục AppData không ghi được, service chưa sẵn sàng...) đều làm
        // VS báo "VibeLorPackage did not load correctly" và extension chết toàn bộ.
        // Lỗi được ghi log + dùng mặc định, package vẫn load và đăng ký lệnh.
        protected override async Task InitializeAsync(CancellationToken cancellationToken, IProgress<ServiceProgressData> progress)
        {
            Instance = this;
            string appDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "VibeLor", "VS2022");
            try
            {
                Storage = new Storage(appDir, Dpapi.Protect, Dpapi.Unprotect);
                Settings = Storage.LoadSettings();
                // Đồng bộ skill đóng kèm (ghi đè bản mới cho user cũ, dọn file cũ đổi tên, giữ nguyên skill user tự thêm)
                SeedSkills();
            }
            catch (Exception ex)
            {
                LogLoadError(appDir, ex);
                if (Settings == null) Settings = new AiSettings();
            }

            await JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            OleMenuCommandService commandService = null;
            try
            {
                // KHÔNG lấy DTE lúc khởi động: ép VS dựng automation object giữa lúc
                // đang nạp solution làm UI thread khựng/Not Responding (user báo
                // 30/12/2026 mở VS rất lag sau khi cài). VsHost tự lấy DTE lười
                // khi agent thật sự cần (mở file, Error List, solution...).
                Host = new VsHost(null);
                commandService = await GetServiceAsync(typeof(IMenuCommandService)) as OleMenuCommandService;
            }
            catch (Exception ex)
            {
                LogLoadError(appDir, ex);
            }
            if (commandService == null)
            {
                // Thử lấy lại một lần + ghi log thay vì chết lặng không menu
                try { commandService = await GetServiceAsync(typeof(IMenuCommandService)) as OleMenuCommandService; }
                catch (Exception ex) { LogLoadError(appDir, ex); }
                if (commandService == null)
                    LogLoadError(appDir, new Exception("IMenuCommandService null sau 2 lần thử — menu VibeLor có thể không hiện, View > Other Windows vẫn mở được tool window."));
            }
            // Tool window dựng trước package init (orphan) thì gắn settings/host thật vào
            if (Chat != null) Chat.AttachPackage(Storage, Settings, Host);
            if (commandService != null)
            {
                AddCommand(commandService, CommandIds.ShowToolWindow, (s, e) => ShowToolWindow());
                AddCommand(commandService, CommandIds.OpenSettings, (s, e) => { ShowToolWindow(); if (Chat != null) Chat.OpenSettings(); });
                AddCommand(commandService, CommandIds.NewChat, (s, e) => { ShowToolWindow(); if (Chat != null) Chat.NewChat(); });
                AddCommand(commandService, CommandIds.ExplainSelection, (s, e) => SelectionPrompt("Giải thích đoạn code đang chọn, ngắn gọn, nêu vai trò và điểm cần chú ý."));
                AddCommand(commandService, CommandIds.CommentSelection, (s, e) => SelectionPrompt("Viết chú thích (comment/doc comment) cho đoạn code đang chọn bằng tiếng Việt: giải thích ý định/lý do và điểm cần lưu ý, không lặp lại code, không đổi logic. Áp dụng trực tiếp vào file rồi build kiểm chứng."));
                AddCommand(commandService, CommandIds.FixSelection, (s, e) => SelectionPrompt("Tìm và sửa lỗi trong đoạn code đang chọn. Đọc ngữ cảnh file trước, sửa tối thiểu, build lại kiểm chứng."));
                AddCommand(commandService, CommandIds.RefactorSelection, (s, e) => SelectionPrompt("Refactor đoạn code đang chọn cho sạch, giữ nguyên hành vi, build/test kiểm chứng."));
                AddCommand(commandService, CommandIds.AddTestsSelection, (s, e) => SelectionPrompt("Viết unit test cho đoạn code đang chọn theo framework sẵn có của solution, chạy test kiểm chứng."));
                AddCommand(commandService, CommandIds.InlineComplete, (s, e) => InlineCompletion.TriggerManual());
            }

            // Hiện mặc định lên UI khi mở VS (user chốt 30/12/2026: cài xong không
            // thấy tool đâu cả, để hiển thị mặc định, không cần thì đóng lại) —
            // nhưng HOÃN tới khi VS rảnh (ApplicationIdle), không ép dựng tool
            // window/WPF đồng bộ ngay trong InitializeAsync giữa lúc VS đang nạp
            // solution: đó là nguyên nhân mở VS lag/xoay Not Responding user báo
            // 30/12/2026. Tab vẫn tự hiện sau khi khởi động xong, không cần menu.
            // Đóng tab chỉ ẩn trong phiên hiện tại; tắt hẳn tự hiện thì bỏ tick
            // trong Cài đặt. Lỗi hiện cửa sổ ghi log, không giết package load.
            if (Settings != null && Settings.ShowOnStartup)
            {
                var dispatcher = System.Windows.Application.Current != null
                    ? System.Windows.Application.Current.Dispatcher : null;
                if (dispatcher != null)
                {
                    dispatcher.BeginInvoke(
                        System.Windows.Threading.DispatcherPriority.ApplicationIdle,
                        new Action(() =>
                        {
                            try { ShowToolWindow(); }
                            catch (Exception ex) { LogLoadError(appDir, ex); }
                        }));
                }
                else
                    LogLoadError(appDir, new Exception("Không có WPF Dispatcher lúc init — tab VibeLor không tự hiện, mở tay bằng View > Other Windows > VibeLor."));
            }
        }

        internal static void LogLoadError(string appDir, Exception ex)
        {
            try
            {
                Directory.CreateDirectory(appDir);
                File.AppendAllText(Path.Combine(appDir, "package-load.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + ex + Environment.NewLine);
            }
            catch { }
        }

        private void SeedSkills()
        {
            try
            {
                string assemblyDir = Path.GetDirectoryName(typeof(VibeLorPackage).Assembly.Location);
                string bundled = Path.Combine(assemblyDir, "skills");
                SkillLibrary.SeedBundledSkills(bundled, Storage.DefaultSkillsFolder);
            }
            catch { }
        }

        private void AddCommand(OleMenuCommandService service, int id, EventHandler handler)
        {
            var commandId = new CommandID(Guids.CommandSet, id);
            // Bọc mọi lệnh: exception trong handler (vd dựng tool window lỗi) không được
            // thoát ra shell VS thành hộp thoại cụt "Exception has been thrown by the
            // target of an invocation" — ghi log đầy đủ inner exception + hiện nguyên nhân.
            service.AddCommand(new MenuCommand((sender, e) =>
            {
                try { handler(sender, e); }
                catch (Exception ex) { ReportError(ex); }
            }, commandId));
        }

        internal static void ReportError(Exception ex)
        {
            string appDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "VibeLor", "VS2022");
            LogLoadError(appDir, ex);
            var inner = ex;
            while (inner.InnerException != null) inner = inner.InnerException;
            System.Windows.MessageBox.Show(
                "VibeLor gặp lỗi: " + inner.GetType().Name + ": " + inner.Message +
                "\n\nChi tiết đầy đủ trong: " + Path.Combine(appDir, "package-load.log"),
                "VibeLor", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
        }

        internal void ShowToolWindow()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var window = FindToolWindow(typeof(ChatToolWindow), 0, true);
            if (window == null || window.Frame == null) throw new NotSupportedException("Không mở được cửa sổ VibeLor.");
            ErrorHandler.ThrowOnFailure(((IVsWindowFrame)window.Frame).Show());
        }

        private void SelectionPrompt(string instruction)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            ShowToolWindow();
            string selected = Host != null ? Host.SelectedText : "";
            string file = Host != null ? Host.ActiveFilePath : "";
            string prompt = instruction;
            if (!string.IsNullOrEmpty(file)) prompt += "\nFile: " + file;
            if (!string.IsNullOrEmpty(selected)) prompt += "\n```\n" + selected + "\n```";
            if (Chat == null)
            {
                System.Windows.MessageBox.Show("VibeLor chưa sẵn sàng. Mở View > Other Windows > VibeLor rồi thử lại.",
                    "VibeLor", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                return;
            }
            {
                var task = Chat.SendPromptAsync(prompt);
                var ignored = task.ContinueWith(t => { var ex = t.Exception; }, CancellationToken.None,
                    System.Threading.Tasks.TaskContinuationOptions.OnlyOnFaulted,
                    System.Threading.Tasks.TaskScheduler.Default);
            }
        }
    }

    [Guid(Guids.ToolWindowGuidString)]
    public class ChatToolWindow : ToolWindowPane
    {
        public ChatToolWindow() : base(null)
        {
            Caption = "VibeLor";
            var package = VibeLorPackage.Instance;
            Storage storage;
            AiSettings settings;
            VsHost host;
            if (package != null && package.Storage != null && package.Settings != null)
            {
                storage = package.Storage;
                settings = package.Settings;
                host = package.Host;
            }
            else
            {
                string appDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "VibeLor", "VS2022");
                storage = new Storage(appDir, Dpapi.Protect, Dpapi.Unprotect);
                settings = storage.LoadSettings();
                host = null;
            }
            try
            {
                var chat = new ChatControl(storage, settings, host);
                if (package != null) package.Chat = chat;
                Content = chat;
            }
            catch (Exception ex)
            {
                // Constructor tool window ném lỗi -> VS chỉ hiện "Exception has been
                // thrown by the target of an invocation" không rõ nguyên nhân.
                // Bắt tại đây: ghi log inner đầy đủ, hiện lỗi ngay trong tab.
                string appDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "VibeLor", "VS2022");
                VibeLorPackage.LogLoadError(appDir, ex);
                var inner = ex;
                while (inner.InnerException != null) inner = inner.InnerException;
                Content = new System.Windows.Controls.TextBlock
                {
                    Text = "VibeLor không dựng được giao diện.\n\n" +
                           inner.GetType().Name + ": " + inner.Message +
                           "\n\nChi tiết: " + Path.Combine(appDir, "package-load.log") +
                           "\nGửi file log này cho người sửa extension.",
                    TextWrapping = System.Windows.TextWrapping.Wrap,
                    Margin = new System.Windows.Thickness(16)
                };
            }
        }
    }
}
