using System;
using System.IO;
using System.Text;
using EnvDTE;
using EnvDTE80;
using IndustrialAI.Core;
using Microsoft.VisualStudio.Shell;

namespace IndustrialAI.VS2022
{
    /// <summary>Cầu nối Visual Studio: solution, file đang mở, vùng chọn, Error List.</summary>
    internal class VsHost : IHostServices
    {
        private readonly DTE2 _dte;
        public VsHost(DTE2 dte) { _dte = dte; }

        public string WorkspaceRoot
        {
            get
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                try
                {
                    if (_dte.Solution != null && !string.IsNullOrEmpty(_dte.Solution.FullName))
                        return Path.GetDirectoryName(_dte.Solution.FullName);
                    if (_dte.ActiveDocument != null && !string.IsNullOrEmpty(_dte.ActiveDocument.FullName))
                        return Path.GetDirectoryName(_dte.ActiveDocument.FullName);
                }
                catch { }
                return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            }
        }

        public string SolutionName
        {
            get
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                try
                {
                    return _dte.Solution != null && !string.IsNullOrEmpty(_dte.Solution.FullName)
                        ? Path.GetFileName(_dte.Solution.FullName) : "";
                }
                catch { return ""; }
            }
        }

        public string ActiveFilePath
        {
            get
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                try { return _dte.ActiveDocument != null ? _dte.ActiveDocument.FullName : ""; }
                catch { return ""; }
            }
        }

        public string SelectedText
        {
            get
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                try
                {
                    var sel = _dte.ActiveDocument != null ? _dte.ActiveDocument.Selection as TextSelection : null;
                    return sel != null ? sel.Text ?? "" : "";
                }
                catch { return ""; }
            }
        }

        public void OpenFile(string path, int line)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                var window = _dte.ItemOperations.OpenFile(path);
                window.Activate();
                var sel = _dte.ActiveDocument.Selection as TextSelection;
                if (sel != null && line > 0) sel.GotoLine(line, false);
            }
            catch { }
        }

        public string GetDiagnostics()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                var errorList = _dte.ToolWindows.ErrorList;
                var items = errorList.ErrorItems;
                if (items.Count == 0) return "Error List trống: không có lỗi/cảnh báo.";
                var sb = new StringBuilder();
                int shown = 0;
                for (int i = 1; i <= items.Count && shown < 100; i++)
                {
                    var item = items.Item(i);
                    sb.Append(item.ErrorLevel).Append(" ").Append(item.FileName)
                      .Append(":").Append(item.Line).Append(" ").AppendLine(item.Description);
                    shown++;
                }
                if (items.Count > shown) sb.AppendLine("…và " + (items.Count - shown) + " mục nữa.");
                return sb.ToString();
            }
            catch (Exception ex) { return "Không lấy được Error List: " + ex.Message; }
        }
    }
}
