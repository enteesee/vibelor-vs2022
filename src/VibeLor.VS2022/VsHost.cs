using System;
using System.IO;
using System.Text;
using EnvDTE;
using EnvDTE80;
using VibeLor.Core;
using Microsoft.VisualStudio.Shell;

namespace VibeLor.VS2022
{
    /// <summary>Cầu nối Visual Studio: solution, file đang mở, vùng chọn, Error List.
    /// An toàn khi gọi từ luồng nền (Agent.RunAsync): tự chuyển về UI thread qua JoinableTaskFactory.</summary>
    internal class VsHost : IHostServices
    {
        private DTE2 _dte;
        public VsHost(DTE2 dte) { _dte = dte; }

        // DTE có thể chưa sẵn sàng lúc package init: lấy lười mỗi lần cần thay vì giữ null cả phiên.
        private DTE2 Dte
        {
            get
            {
                if (_dte == null)
                {
                    try { _dte = ServiceProvider.GlobalProvider.GetService(typeof(EnvDTE.DTE)) as DTE2; }
                    catch { }
                }
                return _dte;
            }
        }

        private T OnUiThread<T>(Func<T> action)
        {
            if (ThreadHelper.CheckAccess()) return action();
            return ThreadHelper.JoinableTaskFactory.Run(async () =>
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                return action();
            });
        }

        private void OnUiThread(Action action)
        {
            if (ThreadHelper.CheckAccess()) { action(); return; }
            ThreadHelper.JoinableTaskFactory.Run(async () =>
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                action();
            });
        }

        public string WorkspaceRoot
        {
            get
            {
                return OnUiThread(() =>
                {
                    ThreadHelper.ThrowIfNotOnUIThread();
                    try
                    {
                        var dte = Dte;
                        if (dte != null && dte.Solution != null && !string.IsNullOrEmpty(dte.Solution.FullName))
                            return Path.GetDirectoryName(dte.Solution.FullName);
                        if (dte != null && dte.ActiveDocument != null && !string.IsNullOrEmpty(dte.ActiveDocument.FullName))
                            return Path.GetDirectoryName(dte.ActiveDocument.FullName);
                    }
                    catch { }
                    return ""; // không đoán MyDocuments: agent phải báo chưa mở solution thay vì sửa nhầm chỗ
                });
            }
        }

        public string SolutionName
        {
            get
            {
                return OnUiThread(() =>
                {
                    ThreadHelper.ThrowIfNotOnUIThread();
                    try
                    {
                        var dte = Dte; return dte != null && dte.Solution != null && !string.IsNullOrEmpty(dte.Solution.FullName)
                            ? Path.GetFileName(dte.Solution.FullName) : "";
                    }
                    catch { return ""; }
                });
            }
        }

        public string ActiveFilePath
        {
            get
            {
                return OnUiThread(() =>
                {
                    ThreadHelper.ThrowIfNotOnUIThread();
                    try { var dte = Dte; return dte != null && dte.ActiveDocument != null ? dte.ActiveDocument.FullName : ""; }
                    catch { return ""; }
                });
            }
        }

        public string SelectedText
        {
            get
            {
                return OnUiThread(() =>
                {
                    ThreadHelper.ThrowIfNotOnUIThread();
                    try
                    {
                        var dte = Dte;
                        var sel = dte != null && dte.ActiveDocument != null ? dte.ActiveDocument.Selection as TextSelection : null;
                        string text = sel != null ? sel.Text ?? "" : "";
                        return text.Length > 20000 ? text.Substring(0, 20000) + "\n…(đoạn chọn quá dài, đã cắt)" : text;
                    }
                    catch { return ""; }
                });
            }
        }

        public void OpenFile(string path, int line)
        {
            OnUiThread(() =>
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                try
                {
                    var dte = Dte;
                    if (dte == null) throw new Exception("Chưa kết nối được Visual Studio (DTE) để mở file.");
                    var window = dte.ItemOperations.OpenFile(path);
                    window.Activate();
                    var sel = dte.ActiveDocument != null ? dte.ActiveDocument.Selection as TextSelection : null;
                    if (sel != null && line > 0) sel.GotoLine(line, false);
                }
                catch (Exception ex) { throw new Exception("Không mở được file " + path + ": " + ex.Message); }
            });
        }

        public string GetDiagnostics()
        {
            return OnUiThread(() =>
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                try
                {
                    var dte = Dte;
                    if (dte == null) return "(chưa kết nối DTE)";
                    var items = dte.ToolWindows.ErrorList.ErrorItems;
                    int total = items.Count; // chụp số lượng trước: build đang chạy làm Count đổi giữa vòng lặp
                    if (total == 0) return "Error List trống: không có lỗi/cảnh báo.";
                    var sb = new StringBuilder();
                    int shown = 0;
                    for (int i = 1; i <= total && shown < 100; i++)
                    {
                        EnvDTE80.ErrorItem item;
                        try { item = items.Item(i); } catch { break; }
                        sb.Append(item.ErrorLevel).Append(" ").Append(item.FileName)
                          .Append(":").Append(item.Line).Append(" ").AppendLine(item.Description);
                        shown++;
                    }
                    if (total > shown) sb.AppendLine("…và " + (total - shown) + " mục nữa.");
                    return sb.ToString();
                }
                catch (Exception ex) { return "Không lấy được Error List: " + ex.Message; }
            });
        }
    }
}
