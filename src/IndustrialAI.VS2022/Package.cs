using System;
using System.ComponentModel.Design;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using EnvDTE80;
using IndustrialAI.Core;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Task = System.Threading.Tasks.Task;

namespace IndustrialAI.VS2022
{
    [PackageRegistration(UseManagedResourcesOnly = true, AllowsBackgroundLoading = true)]
    [InstalledProductRegistration("Industrial AI Assistant", "Vibe code A-Z trong Visual Studio 2022 với API OpenAI-compatible (Qwen 3.8 / gateway nội bộ).", "1.0.0")]
    [ProvideMenuResource("Menus.ctmenu", 1)]
    [ProvideToolWindow(typeof(ChatToolWindow), Style = VsDockStyle.Tabbed, Window = EnvDTE.Constants.vsWindowKindSolutionExplorer)]
    [ProvideAutoLoad(UIContextGuids80.NoSolution, PackageAutoLoadFlags.BackgroundLoad)]
    [ProvideAutoLoad(UIContextGuids80.SolutionExists, PackageAutoLoadFlags.BackgroundLoad)]
    [Guid(Guids.PackageGuidString)]
    public sealed class IndustrialAIPackage : AsyncPackage
    {
        internal static IndustrialAIPackage Instance { get; private set; }
        internal Storage Storage { get; private set; }
        internal AiSettings Settings { get; private set; }
        internal VsHost Host { get; private set; }
        internal ChatControl Chat { get; set; }

        protected override async Task InitializeAsync(CancellationToken cancellationToken, IProgress<ServiceProgressData> progress)
        {
            Instance = this;
            string appDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "IndustrialAI", "VS2022");
            Storage = new Storage(appDir, Dpapi.Protect, Dpapi.Unprotect);
            Settings = Storage.LoadSettings();
            // Skill đóng kèm extension: copy lần đầu vào thư mục người dùng để sửa/thêm được
            SeedSkills(appDir);

            await JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            var dte = await GetServiceAsync(typeof(EnvDTE.DTE)) as DTE2;
            Host = new VsHost(dte);

            var commandService = await GetServiceAsync(typeof(IMenuCommandService)) as OleMenuCommandService;
            if (commandService != null)
            {
                AddCommand(commandService, CommandIds.ShowToolWindow, (s, e) => ShowToolWindow());
                AddCommand(commandService, CommandIds.OpenSettings, (s, e) => { ShowToolWindow(); if (Chat != null) Chat.OpenSettings(); });
                AddCommand(commandService, CommandIds.NewChat, (s, e) => { ShowToolWindow(); if (Chat != null) Chat.NewChat(); });
                AddCommand(commandService, CommandIds.ExplainSelection, (s, e) => SelectionPrompt("Giải thích đoạn code đang chọn, ngắn gọn, nêu vai trò và điểm cần chú ý."));
                AddCommand(commandService, CommandIds.FixSelection, (s, e) => SelectionPrompt("Tìm và sửa lỗi trong đoạn code đang chọn. Đọc ngữ cảnh file trước, sửa tối thiểu, build lại kiểm chứng."));
                AddCommand(commandService, CommandIds.RefactorSelection, (s, e) => SelectionPrompt("Refactor đoạn code đang chọn cho sạch, giữ nguyên hành vi, build/test kiểm chứng."));
                AddCommand(commandService, CommandIds.AddTestsSelection, (s, e) => SelectionPrompt("Viết unit test cho đoạn code đang chọn theo framework sẵn có của solution, chạy test kiểm chứng."));
                AddCommand(commandService, CommandIds.InlineComplete, (s, e) => InlineCompletion.TriggerManual());
            }
        }

        private void SeedSkills(string appDir)
        {
            try
            {
                string assemblyDir = Path.GetDirectoryName(typeof(IndustrialAIPackage).Assembly.Location);
                string bundled = Path.Combine(assemblyDir, "skills");
                if (!Directory.Exists(bundled)) return;
                foreach (var f in Directory.GetFiles(bundled, "*.md"))
                {
                    string dest = Path.Combine(Storage.DefaultSkillsFolder, Path.GetFileName(f));
                    if (!File.Exists(dest)) File.Copy(f, dest);
                }
            }
            catch { }
        }

        private void AddCommand(OleMenuCommandService service, int id, EventHandler handler)
        {
            var commandId = new CommandID(Guids.CommandSet, id);
            service.AddCommand(new MenuCommand(handler, commandId));
        }

        internal void ShowToolWindow()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var window = FindToolWindow(typeof(ChatToolWindow), 0, true);
            if (window == null || window.Frame == null) throw new NotSupportedException("Không mở được cửa sổ Industrial AI.");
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
            if (Chat != null)
            {
                var task = Chat.SendPromptAsync(prompt);
                task.ContinueWith(t => { /* lỗi đã hiện trong chat */ });
            }
        }
    }

    [Guid(Guids.ToolWindowGuidString)]
    public class ChatToolWindow : ToolWindowPane
    {
        public ChatToolWindow() : base(null)
        {
            Caption = "Industrial AI";
            var package = IndustrialAIPackage.Instance;
            var chat = new ChatControl(package.Storage, package.Settings, package.Host);
            package.Chat = chat;
            Content = chat;
        }
    }
}
