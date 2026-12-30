using System;

namespace VibeLor.VS2022
{
    internal static class Guids
    {
        public const string PackageGuidString = "99ca73e9-0cc6-41ff-8c96-0c55042b7289";
        public const string CommandSetGuidString = "5a322dbd-e892-4a38-a925-5726ab1c9dba";
        public const string ToolWindowGuidString = "281d1437-c879-4721-bcab-3312a60d58d0";
        public static readonly Guid CommandSet = new Guid(CommandSetGuidString);
    }

    internal static class CommandIds
    {
        public const int ShowToolWindow = 0x0100;
        public const int ExplainSelection = 0x0101;
        public const int FixSelection = 0x0102;
        public const int RefactorSelection = 0x0103;
        public const int AddTestsSelection = 0x0104;
        public const int OpenSettings = 0x0105;
        public const int NewChat = 0x0106;
        public const int InlineComplete = 0x0107;
        public const int CommentSelection = 0x0108;
    }
}
