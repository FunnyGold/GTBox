// 仅提供 RuntimeDictionary 所需的最小 Segment 字段；RuntimeInjection.cs / RuntimeDictionary.cs 直接链接生产源码。
namespace GTBox.Core.Models
{
    public sealed class Segment
    {
        public string File { get; set; } = "";
        public string Locator { get; set; } = "";
        public string Original { get; set; } = "";
        public string Translated { get; set; } = "";
        public string Kind { get; set; } = "other";
    }
}
