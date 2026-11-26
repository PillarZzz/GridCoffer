using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using KeePassLib;

namespace AccountBook
{
    using L = Look;

    internal static class SiteIcons
    {
        static readonly Dictionary<string, BitmapImage> customCache = new Dictionary<string, BitmapImage>();
        static BitmapImage googleMark;
        static Geometry githubMark;

        public sealed class PresetOption
        {
            public readonly string Key, Label, Glyph;
            public PresetOption(string key, string label, string glyph) { Key = key; Label = label; Glyph = glyph; }
        }

        public sealed class ColorOption
        {
            public readonly string Key, Top, Bottom;
            public ColorOption(string key, string top, string bottom) { Key = key; Top = top; Bottom = bottom; }
        }

        public static readonly ColorOption[] Colors = {
            new ColorOption("blue",   "#1E90FF", "#0066DB"),
            new ColorOption("red",    "#FF4D4F", "#D91C24"),
            new ColorOption("green",  "#2AC769", "#159947"),
            new ColorOption("orange", "#FF9333", "#E66000"),
            new ColorOption("purple", "#9B6BFF", "#6A35E8"),
            new ColorOption("pink",   "#FF5C93", "#DE2868"),
            new ColorOption("teal",   "#1CC2C8", "#0A8F9E"),
            new ColorOption("slate",  "#4A5568", "#232833")
        };

        public static readonly PresetOption[] Presets = {
            new PresetOption("mail",    "邮箱",   "M3.5,6.5 L20.5,6.5 Q21.5,6.5 21.5,7.5 L21.5,16.5 Q21.5,17.5 20.5,17.5 L3.5,17.5 Q2.5,17.5 2.5,16.5 L2.5,7.5 Q2.5,6.5 3.5,6.5 Z M3.5,7.5 L12,13 L20.5,7.5"),
            new PresetOption("cloud",   "云服务", "M7.5,18 L17.5,18 A3.8,3.8 0 0 0 18.2,10.5 A5.4,5.4 0 0 0 7.8,9.2 A4.2,4.2 0 0 0 7.5,18 Z"),
            new PresetOption("card",    "金融",   "M3,7 Q3,5.5 4.5,5.5 L19.5,5.5 Q21,5.5 21,7 L21,17 Q21,18.5 19.5,18.5 L4.5,18.5 Q3,18.5 3,17 Z M3,10 L21,10 M6.5,14.5 L10.5,14.5"),
            new PresetOption("chat",    "社交",   "M4.5,5.5 L19.5,5.5 Q21,5.5 21,7 L21,15 Q21,16.5 19.5,16.5 L10.5,16.5 L6.5,20 L6.5,16.5 L4.5,16.5 Q3,16.5 3,15 L3,7 Q3,5.5 4.5,5.5 Z"),
            new PresetOption("bag",     "购物",   "M5.5,8.5 L18.5,8.5 L19.5,19.5 L4.5,19.5 Z M8.5,8.5 L8.5,6.8 A3.5,3.5 0 0 1 15.5,6.8 L15.5,8.5"),
            new PresetOption("play",    "影音",   "M8,6 L18.5,12 L8,18 Z"),
            new PresetOption("music",   "音乐",   "M9,17.5 A2.5,2.5 0 1 1 9,12.5 A2.5,2.5 0 1 1 9,17.5 M18,15.5 A2.5,2.5 0 1 1 18,10.5 A2.5,2.5 0 1 1 18,15.5 M11.5,15 L11.5,5.5 L20.5,4 L20.5,13"),
            new PresetOption("game",    "游戏",   "M6,9 L18,9 Q21,9 21,13 L20,17 Q19.5,19 17.5,18 L15,16 L9,16 L6.5,18 Q4.5,19 4,17 L3,13 Q3,9 6,9 Z M7.5,12.5 L10.5,12.5 M9,11 L9,14 M15.5,12 L15.5,12.2 M17.5,13.5 L17.5,13.7"),
            new PresetOption("sparkle", "AI",     "M12,3 L14.2,9.8 L21,12 L14.2,14.2 L12,21 L9.8,14.2 L3,12 L9.8,9.8 Z"),
            new PresetOption("code",    "开发",   "M8.5,7.5 L3.5,12 L8.5,16.5 M15.5,7.5 L20.5,12 L15.5,16.5 M13.5,5.5 L10.5,18.5"),
            new PresetOption("server",  "服务器", "M4,5 L20,5 L20,10.5 L4,10.5 Z M4,13.5 L20,13.5 L20,19 L4,19 Z M7.5,7.8 L7.6,7.8 M7.5,16.2 L7.6,16.2"),
            new PresetOption("edu",     "学习",   "M2.5,9.5 L12,5 L21.5,9.5 L12,14 Z M6,11.5 L6,16.8 C6,18.2 8.7,19.5 12,19.5 C15.3,19.5 18,18.2 18,16.8 L18,11.5"),
            new PresetOption("work",    "办公",   "M4,8.5 L20,8.5 Q21,8.5 21,9.5 L21,18.5 Q21,19.5 20,19.5 L4,19.5 Q3,19.5 3,18.5 L3,9.5 Q3,8.5 4,8.5 Z M9,8.5 L9,6 Q9,5 10,5 L14,5 Q15,5 15,6 L15,8.5"),
            new PresetOption("key",     "安全",   "M14.5,5.5 A4.5,4.5 0 1 1 10.5,12.8 L7.5,15.8 5.5,15.8 5.5,18.8 2.8,18.8 2.8,15.5 9.8,8.5 A4.5,4.5 0 0 1 14.5,5.5"),
            new PresetOption("travel",  "出行",   "M12,3 C8.2,3 5.5,5.8 5.5,9.5 C5.5,14.5 12,21 12,21 C12,21 18.5,14.5 18.5,9.5 C18.5,5.8 15.8,3 12,3 Z M12,11.5 A2.2,2.2 0 1 1 12,7.1 A2.2,2.2 0 1 1 12,11.5"),
            new PresetOption("web",     "网站",   "M12,3.5 A8.5,8.5 0 1 1 11.9,3.5 M3.5,12 L20.5,12 M12,3.5 C7.5,7.5 7.5,16.5 12,20.5 C16.5,16.5 16.5,7.5 12,3.5")
        };

        sealed class BrandRule
        {
            public readonly string[] Keys;
            public readonly string Top, Bottom, TextMark, PathData, TextColor;
            public readonly bool WhiteCard, FilledPath;
            public BrandRule(string[] keys, string top, string bottom, string textMark = null, string pathData = null, string textColor = "#FFFFFF", bool whiteCard = false, bool filledPath = false)
            {
                Keys = keys; Top = top; Bottom = bottom; TextMark = textMark; PathData = pathData; TextColor = textColor; WhiteCard = whiteCard; FilledPath = filledPath;
            }
        }

        // 50+ popular Chinese & Global brands matched against BOTH site name and URL host
        static readonly BrandRule[] Brands = {
            // Chinese Email & Telecom
            new BrandRule(new[]{"163.com","163邮箱","网易邮箱","netease","mail.163"}, "#F02B2B", "#C80D18", "163"),
            new BrandRule(new[]{"126.com","126邮箱"}, "#1EB66A", "#0D8F4F", "126"),
            new BrandRule(new[]{"yeah.net","yeah邮箱"}, "#2E8BFF", "#0A5FD6", "YE"),
            new BrandRule(new[]{"mail.qq.com","qq邮箱","foxmail"}, "#25B4FF", "#007AE6", "QQ"),
            new BrandRule(new[]{"sina.com","新浪"}, "#F43530", "#C81915", "浪"),
            new BrandRule(new[]{"sohu.com","搜狐"}, "#FFB800", "#E68A00", "狐"),
            new BrandRule(new[]{"189.cn","天翼"}, "#1C88FF", "#005BC4", "189"),
            new BrandRule(new[]{"139.com","10086","中国移动"}, "#18A0FB", "#0070D2", "139"),

            // Top Chinese Platforms
            new BrandRule(new[]{"weixin","wechat","微信"}, "#09C966", "#059B4B", null, "M9.5,5.5 C5.8,5.5 3,8 3,11.2 C3,12.9 3.9,14.5 5.4,15.5 L4.8,18 L7.5,16.6 C8.1,16.8 8.8,16.9 9.5,16.9 C13.2,16.9 16,14.4 16,11.2 C16,8 13.2,5.5 9.5,5.5 Z M15.8,10.5 C18.8,10.8 21,12.8 21,15.3 C21,16.7 20.2,17.9 19,18.7 L19.5,20.5 L17.4,19.4 C16.6,19.6 15.8,19.7 15,19.7 C12.4,19.7 10.2,18.3 9.7,16.5"),
            new BrandRule(new[]{"qq.com","tencent.com","腾讯"}, "#22B2FF", "#0078E6", "QQ"),
            new BrandRule(new[]{"alipay","支付宝"}, "#1B82FF", "#005CE6", "支"),
            new BrandRule(new[]{"taobao","淘宝"}, "#FF6A00", "#E84300", "淘"),
            new BrandRule(new[]{"tmall","天猫"}, "#FF1E3C", "#CC0022", "猫"),
            new BrandRule(new[]{"jd.com","京东"}, "#E8271E", "#B8120B", "JD"),
            new BrandRule(new[]{"pinduoduo","yangkeduo","拼多多","pdd"}, "#F0382B", "#C81D13", "拼"),
            new BrandRule(new[]{"bilibili","b站","哔哩"}, "#FF759C", "#E84878", null, "M5,7.5 L19,7.5 Q21,7.5 21,9.5 L21,17.5 Q21,19.5 19,19.5 L5,19.5 Q3,19.5 3,17.5 L3,9.5 Q3,7.5 5,7.5 Z M8,4 L10.5,7.5 M16,4 L13.5,7.5 M8.5,12.5 L8.5,14.5 M15.5,12.5 L15.5,14.5"),
            new BrandRule(new[]{"douyin","tiktok","抖音"}, "#232533", "#11121A", null, "M14.5,4.5 L14.5,15.2 A3.6,3.6 0 1 1 11.2,11.6 M14.5,6.8 C15.8,8.5 17.5,9.3 19.5,9.5"),
            new BrandRule(new[]{"xiaohongshu","小红书","xhs"}, "#FF2E4D", "#D91433", "红"),
            new BrandRule(new[]{"zhihu","知乎"}, "#0077FF", "#0052CC", "知"),
            new BrandRule(new[]{"weibo","微博"}, "#F02832", "#C4121C", "微"),
            new BrandRule(new[]{"baidu","百度"}, "#3546FF", "#1F29CC", "百"),
            new BrandRule(new[]{"aliyun","alibabacloud","阿里云"}, "#FF7A1A", "#E65200", null, "M6.5,8 L4,10.5 L4,13.5 L6.5,16 M17.5,8 L20,10.5 L20,13.5 L17.5,16 M9,12 L15,12"),
            new BrandRule(new[]{"qcloud","cloud.tencent","腾讯云"}, "#1A82FF", "#0055D4", null, "M7.5,17.5 L17.5,17.5 A3.8,3.8 0 0 0 18.2,10 A5.4,5.4 0 0 0 7.8,8.8 A4.2,4.2 0 0 0 7.5,17.5 Z"),
            new BrandRule(new[]{"huawei","华为"}, "#E01A38", "#B30B24", "华"),
            new BrandRule(new[]{"feishu","larksuite","飞书"}, "#00C8B4", "#2E6BFF", null, "M4.5,16.5 L12,4.5 L19.5,16.5 L12,13.5 Z"),
            new BrandRule(new[]{"dingtalk","钉钉"}, "#1492FF", "#0069D9", null, "M5,7.5 L19,10 L13.5,13.5 L16,19 L8.5,13.5 Z"),
            new BrandRule(new[]{"meituan","美团"}, "#FFD400", "#F2B800", "美", null, "#1D1D1F"),
            new BrandRule(new[]{"douban","豆瓣"}, "#199B45", "#0B752E", "豆"),
            new BrandRule(new[]{"12306","铁路"}, "#2180E8", "#0F59B8", "12306"),
            new BrandRule(new[]{"ctrip","携程"}, "#268AFF", "#005EE0", "程"),
            new BrandRule(new[]{"csdn"}, "#FC5531", "#D93818", "C"),
            new BrandRule(new[]{"juejin","掘金"}, "#1E80FF", "#0057D9", "掘"),
            new BrandRule(new[]{"gitee","码云"}, "#D92632", "#A81620", "G"),
            new BrandRule(new[]{"mi.com","xiaomi","小米"}, "#FF6900", "#E05200", "MI"),
            new BrandRule(new[]{"wps.cn","wps"}, "#2E7BFF", "#0B52D4", "W"),
            new BrandRule(new[]{"quark","夸克"}, "#3A6BFF", "#2044D4", "夸"),
            new BrandRule(new[]{"iqiyi","爱奇艺"}, "#00C83C", "#00992C", "奇"),
            new BrandRule(new[]{"youku","优酷"}, "#1C92FF", "#0060D4", "酷"),
            new BrandRule(new[]{"music.163","网易云"}, "#EC2A2A", "#C41212", null, "M9,17.5 A2.5,2.5 0 1 1 9,12.5 A2.5,2.5 0 1 1 9,17.5 M18,15.5 A2.5,2.5 0 1 1 18,10.5 A2.5,2.5 0 1 1 18,15.5 M11.5,15 L11.5,5.5 L20.5,4 L20.5,13"),

            // Global Tech, AI, Dev, Entertainment
            new BrandRule(new[]{"gmail"}, "#EA4335", "#C5221F", null, "M3.5,6.5 L20.5,6.5 L20.5,17.5 L3.5,17.5 Z M3.5,7 L12,13 L20.5,7"),
            new BrandRule(new[]{"openai","chatgpt"}, "#16B38E", "#0C8568", null, "M12,3.5 L14.5,9.5 L20.5,12 L14.5,14.5 L12,20.5 L9.5,14.5 L3.5,12 L9.5,9.5 Z"),
            new BrandRule(new[]{"claude","anthropic"}, "#E07D5B", "#C25937", null, "M12,4 L12,20 M4,12 L20,12 M6.3,6.3 L17.7,17.7 M17.7,6.3 L6.3,17.7"),
            new BrandRule(new[]{"deepseek"}, "#5271FF", "#2D4CE0", null, "M12,3.5 L14.2,9.8 L20.5,12 L14.2,14.2 L12,20.5 L9.8,14.2 L3.5,12 L9.8,9.8 Z"),
            new BrandRule(new[]{"gemini"}, "#4E8DF5", "#8E5CE6", null, "M12,3 L14.5,9.5 L21,12 L14.5,14.5 L12,21 L9.5,14.5 L3,12 L9.5,9.5 Z", "#FFFFFF", false, true),
            new BrandRule(new[]{"kimi","moonshot"}, "#2A2E3B", "#141720", "K"),
            new BrandRule(new[]{"doubao","豆包"}, "#267DFF", "#0A56D4", "豆"),
            new BrandRule(new[]{"apple.com","icloud","苹果"}, "#3A3A3F", "#1D1D1F", null, "M7.5,17.5 L17.5,17.5 A3.8,3.8 0 0 0 18.2,10 A5.4,5.4 0 0 0 7.8,8.8 A4.2,4.2 0 0 0 7.5,17.5 Z"),
            new BrandRule(new[]{"outlook","hotmail","live.com","microsoft","office","微软"}, "#0078D4", "#005A9E", null, "M4,4 L11,4 L11,11 L4,11 Z M13,4 L20,4 L20,11 L13,11 Z M4,13 L11,13 L11,20 L4,20 Z M13,13 L20,13 L20,20 L13,20 Z", "#FFFFFF", false, true),
            new BrandRule(new[]{"proton.me","protonmail","proton"}, "#7A5AF8", "#5934D6", "P"),
            new BrandRule(new[]{"notion.so","notion.site","notion"}, "#FFFFFF", "#F5F5F7", "N", null, "#1D1D1F", true),
            new BrandRule(new[]{"x.com","twitter"}, "#222226", "#0D0D10", "𝕏"),
            new BrandRule(new[]{"youtube","youtu.be"}, "#FF1F1F", "#CC0000", null, "M9.5,7 L17.5,12 L9.5,17 Z", "#FFFFFF", false, true),
            new BrandRule(new[]{"steam","steampowered"}, "#283E59", "#142030", null, "M6,9 L18,9 Q21,9 21,13 L20,17 Q19.5,19 17.5,18 L15,16 L9,16 L6.5,18 Q4.5,19 4,17 L3,13 Q3,9 6,9 Z M7.5,12.5 L10.5,12.5 M9,11 L9,14"),
            new BrandRule(new[]{"discord"}, "#6875F5", "#4E5AE0", null, "M4.5,6.5 L19.5,6.5 Q21,6.5 21,8 L21,15.5 Q21,17 19.5,17 L14,17 L12,19.5 L10,17 L4.5,17 Q3,17 3,15.5 L3,8 Q3,6.5 4.5,6.5 Z M9,11.5 L9,12.5 M15,11.5 L15,12.5"),
            new BrandRule(new[]{"telegram","t.me"}, "#33B5F5", "#1C8FD6", null, "M20,4.5 L3.5,11 L9.5,13.5 L17,7.5 L11.5,14.5 L11.5,19 L14.5,16 L18,18.5 Z"),
            new BrandRule(new[]{"figma"}, "#2C2C30", "#18181B", "F"),
            new BrandRule(new[]{"cloudflare"}, "#F78A29", "#DE6609", null, "M7.5,17.5 L17.5,17.5 A3.8,3.8 0 0 0 18.2,10 A5.4,5.4 0 0 0 7.8,8.8 A4.2,4.2 0 0 0 7.5,17.5 Z"),
            new BrandRule(new[]{"aws.amazon","amazon","亚马逊"}, "#2F3D4F", "#1B2533", "a", null, "#FF9900"),
            new BrandRule(new[]{"netflix"}, "#1E1E22", "#0D0D0F", "N", null, "#E50914"),
            new BrandRule(new[]{"spotify"}, "#21C95D", "#159B43", null, "M5.5,9.5 C9.5,8 14.5,8.2 18.5,10 M6.5,13 C10,11.8 14,12 17.5,13.5 M7.5,16.2 C10.5,15.3 13.5,15.5 16.2,16.7"),
            new BrandRule(new[]{"paypal"}, "#0079C1", "#003087", "P"),
            new BrandRule(new[]{"reddit"}, "#FF571A", "#E03D00", "r/"),
            new BrandRule(new[]{"linkedin","领英"}, "#1676D2", "#0A52A0", "in"),
            new BrandRule(new[]{"gitlab"}, "#FC7732", "#E24329", null, "M12,19 L4.5,12 L7,5 L9.5,11 L14.5,11 L17,5 L19.5,12 Z"),
            new BrandRule(new[]{"docker"}, "#2B9DF2", "#1472C4", null, "M4,13 L20,13 C19.5,17 16.5,19 12,19 C7.5,19 4.5,17 4,13 Z M7,9.5 L10,9.5 L10,12.5 L7,12.5 Z M11,9.5 L14,9.5 L14,12.5 L11,12.5 Z M11,6 L14,6 L14,9 L11,9 Z"),
            new BrandRule(new[]{"vercel"}, "#222226", "#0D0D0F", null, "M12,5.5 L19.5,18 L4.5,18 Z", "#FFFFFF", false, true),
            new BrandRule(new[]{"slack"}, "#611F69", "#43124A", "#"),
            new BrandRule(new[]{"dropbox"}, "#0073FF", "#0051CC", "D"),
            new BrandRule(new[]{"1password","bitwarden"}, "#1A8CFF", "#0057C2", null, "M12,3.5 L19,6.5 L19,12 C19,16.5 16,19.8 12,21 C8,19.8 5,16.5 5,12 L5,6.5 Z M12,9.5 L12,14.5")
        };

        sealed class CategoryRule
        {
            public readonly string[] Keys;
            public readonly string PresetKey, ColorKey;
            public CategoryRule(string[] keys, string presetKey, string colorKey) { Keys = keys; PresetKey = presetKey; ColorKey = colorKey; }
        }

        static readonly CategoryRule[] Categories = {
            new CategoryRule(new[]{"邮箱","邮件","mail","email","smtp","imap","webmail"}, "mail", "blue"),
            new CategoryRule(new[]{"银行","bank","金融","证券","基金","理财","信用卡","钱包","支付","pay","wallet","icbc","cmb","ccb","abc","boc"}, "card", "green"),
            new CategoryRule(new[]{"云","cloud","网盘","云盘","drive","pan","nas","oss","s3","storage"}, "cloud", "blue"),
            new CategoryRule(new[]{"服务器","server","ssh","vps","host","router","路由","后台","管理","admin","panel","console","wifi","vpn"}, "server", "slate"),
            new CategoryRule(new[]{"游戏","game","play","epic","xbox","psn","switch","nintendo","米哈游","mihoyo","hoyoverse","riot","blizzard","暴雪"}, "game", "purple"),
            new CategoryRule(new[]{"购物","商城","商店","shop","store","mall","buy","电商"}, "bag", "orange"),
            new CategoryRule(new[]{"视频","影视","电影","直播","video","tv","live","movie","anime","影院"}, "play", "pink"),
            new CategoryRule(new[]{"音乐","music","fm","电台","音频","歌曲"}, "music", "pink"),
            new CategoryRule(new[]{"ai","gpt","llm","bot","模型","智能"}, "sparkle", "purple"),
            new CategoryRule(new[]{"学校","大学","教务","教育","edu","学习","课程","图书","学堂","学院","考试"}, "edu", "teal"),
            new CategoryRule(new[]{"论坛","社区","bbs","forum","blog","博客","社交"}, "chat", "teal"),
            new CategoryRule(new[]{"代码","git","dev","code","api","npm","pypi","开发","编程"}, "code", "slate"),
            new CategoryRule(new[]{"办公","公司","企业","oa","erp","hr","考勤","工作","office","work"}, "work", "blue"),
            new CategoryRule(new[]{"出行","机票","火车","酒店","旅行","travel","flight","hotel","地图","打车"}, "travel", "orange")
        };

        public static void InvalidateCache(string uuidHex)
        {
            if (!string.IsNullOrEmpty(uuidHex))
                customCache.Remove(uuidHex);
        }

        public static Border Render(Book book, PwGroup site, double size)
        {
            string name = site == null ? "" : (site.Name ?? "");
            string url = site == null ? "" : Book.SiteUrl(site);

            // Tier 1a: Encrypted custom PNG icon inside KDBX
            if (book != null && site != null && site.CustomIconUuid != null && !site.CustomIconUuid.IsZero)
            {
                string key = site.CustomIconUuid.ToHexString();
                BitmapImage bmp;
                if (!customCache.TryGetValue(key, out bmp))
                {
                    byte[] png = book.GetSiteIconPng(site);
                    if (png != null && png.Length > 0)
                    {
                        bmp = DecodeBitmap(png);
                        if (bmp != null) customCache[key] = bmp;
                    }
                }
                if (bmp != null)
                    return ImageTile(bmp, size, true);
            }

            // Tier 1b: User-picked preset icon + color
            string presetSpec = site == null ? "" : Book.SitePresetIcon(site);
            if (!string.IsNullOrEmpty(presetSpec))
            {
                var parts = presetSpec.Split(':');
                if (parts.Length == 2)
                {
                    var p = Presets.FirstOrDefault(x => x.Key == parts[0]);
                    var c = Colors.FirstOrDefault(x => x.Key == parts[1]);
                    if (p != null && c != null)
                        return VectorTile(c.Top, c.Bottom, p.Glyph, size, false);
                }
            }

            return RenderSmart(name, url, size);
        }

        public static Border RenderSmart(string name, string url, double size)
        {
            name = (name ?? "").Trim();
            string host = Book.Host(url ?? "").ToLowerInvariant();
            string lowerName = name.ToLowerInvariant();
            string haystack = (lowerName + " " + host).Trim();

            // Official embedded high-res Google & GitHub icons
            bool isGoogle = lowerName == "google" || lowerName.Contains("谷歌") ||
                ((host == "google.com" || host.EndsWith(".google.com")) && !host.StartsWith("mail."));
            if (isGoogle)
            {
                if (googleMark == null)
                    using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("AccountBook.Google"))
                    {
                        var img = new BitmapImage();
                        img.BeginInit();
                        img.CacheOption = BitmapCacheOption.OnLoad;
                        img.StreamSource = stream;
                        img.EndInit();
                        img.Freeze();
                        googleMark = img;
                    }
                return ImageTile(googleMark, size, false);
            }

            bool isGitHub = lowerName == "github" || host == "github.com" || host.EndsWith(".github.com");
            if (isGitHub)
            {
                if (githubMark == null)
                    using (var sr = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("AccountBook.GitHub")))
                    {
                        githubMark = Geometry.Parse(sr.ReadToEnd());
                        githubMark.Freeze();
                    }
                var tile = WhiteTile(size);
                tile.Child = new System.Windows.Shapes.Path
                {
                    Data = githubMark,
                    Fill = L.B("#1D1D1F"),
                    Stretch = Stretch.Uniform,
                    Width = size * .60,
                    Height = size * .60,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                return tile;
            }

            // Tier 2: Built-in 50+ Brand Emblems
            if (haystack.Length > 0)
            {
                foreach (var rule in Brands)
                {
                    if (rule.Keys.Any(k => haystack.Contains(k)))
                    {
                        if (rule.PathData != null)
                            return VectorTile(rule.Top, rule.Bottom, rule.PathData, size, rule.FilledPath, rule.TextColor);
                        return TextTile(rule.Top, rule.Bottom, rule.TextMark, size, rule.TextColor, rule.WhiteCard);
                    }
                }

                // Tier 3: Semantic Category Auto-Recognition
                foreach (var cat in Categories)
                {
                    if (cat.Keys.Any(k => haystack.Contains(k)))
                    {
                        var p = Presets.First(x => x.Key == cat.PresetKey);
                        var c = Colors.First(x => x.Key == cat.ColorKey);
                        return VectorTile(c.Top, c.Bottom, p.Glyph, size, false);
                    }
                }
            }

            // Tier 4: Smart Vibrant Apple-Squircle Monogram (never an ugly lone digit!)
            string glyph = SmartMonogram(name, host);
            uint hash = 2166136261;
            foreach (char ch in (name.Length > 0 ? name : host))
                hash = (hash ^ ch) * 16777619;
            var col = Colors[hash % (uint)Colors.Length];
            return TextTile(col.Top, col.Bottom, glyph, size, "#FFFFFF", false);
        }

        static string SmartMonogram(string name, string host)
        {
            string s = string.IsNullOrEmpty(name) ? host : name;
            if (string.IsNullOrEmpty(s)) return "·";

            // Extract short numeric brand token (2..4 digits like 4399, 115, 58) instead of a lone "1"
            var numMatch = Regex.Match(s, @"^(\d{2,4})");
            if (numMatch.Success)
                return numMatch.Groups[1].Value;

            // Multi-word English initials (e.g. "My Cloud" -> "MC")
            var words = Regex.Matches(s, @"[A-Za-z]+");
            if (words.Count >= 2 && s.All(c => c < 128))
                return (words[0].Value[0].ToString() + words[1].Value[0].ToString()).ToUpperInvariant();

            // Strip leading domain noise like "www."
            if (s.StartsWith("www.", StringComparison.OrdinalIgnoreCase) && s.Length > 4)
                s = s.Substring(4);

            // Prefer first non-digit letter/CJK character if string starts with single digit
            string first = System.Globalization.StringInfo.GetNextTextElement(s);
            if (first.Length == 1 && char.IsDigit(first[0]))
            {
                var letter = Regex.Match(s, @"[\p{L}]");
                if (letter.Success)
                    return letter.Value.ToUpperInvariant();
            }
            return first.ToUpperInvariant();
        }

        static Border WhiteTile(double size)
        {
            int radius = Math.Max(6, (int)Math.Round(size * 0.27));
            var tile = L.Box("#FFFFFF", radius, "#E2E2E8");
            tile.Width = tile.Height = size;
            return tile;
        }

        static Border ImageTile(BitmapImage bmp, double size, bool fullBleed)
        {
            int radius = Math.Max(6, (int)Math.Round(size * 0.27));
            var tile = WhiteTile(size);
            double pad = fullBleed ? size * 0.72 : size * 0.58;
            var img = new Image
            {
                Source = bmp,
                Width = pad,
                Height = pad,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            tile.Child = img;
            return tile;
        }

        public static Border VectorTile(string top, string bottom, string pathData, double size, bool filled, string strokeHex = "#FFFFFF")
        {
            int radius = Math.Max(6, (int)Math.Round(size * 0.27));
            var tile = new Border
            {
                Width = size,
                Height = size,
                CornerRadius = new CornerRadius(radius),
                Background = L.Grad(top, bottom)
            };
            var host = new Grid();
            // Subtle Apple top specular inner edge
            host.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(Math.Max(5, radius - 0.5)),
                BorderThickness = new Thickness(0, 1, 0, 0),
                BorderBrush = L.B("#35FFFFFF"),
                IsHitTestVisible = false
            });
            var canvas = new Canvas { Width = 24, Height = 24 };
            var p = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(pathData),
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round
            };
            if (filled)
                p.Fill = L.B(strokeHex);
            else
            {
                p.Stroke = L.B(strokeHex);
                p.StrokeThickness = size < 26 ? 2.1 : 1.85;
            }
            canvas.Children.Add(p);
            host.Children.Add(new Viewbox
            {
                Width = size * 0.58,
                Height = size * 0.58,
                Child = canvas,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });
            tile.Child = host;
            return tile;
        }

        static Border TextTile(string top, string bottom, string text, double size, string fgHex, bool whiteCard)
        {
            int radius = Math.Max(6, (int)Math.Round(size * 0.27));
            var tile = new Border
            {
                Width = size,
                Height = size,
                CornerRadius = new CornerRadius(radius),
                Background = L.Grad(top, bottom),
                BorderBrush = whiteCard ? L.B("#E2E2E8") : null,
                BorderThickness = new Thickness(whiteCard ? 1 : 0)
            };
            var host = new Grid();
            if (!whiteCard)
            {
                host.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(Math.Max(5, radius - 0.5)),
                    BorderThickness = new Thickness(0, 1, 0, 0),
                    BorderBrush = L.B("#32FFFFFF"),
                    IsHitTestVisible = false
                });
            }
            double scale = text.Length == 1 ? 0.48 : text.Length == 2 ? 0.39 : text.Length == 3 ? 0.33 : 0.25;
            var tb = new TextBlock
            {
                Text = text,
                FontSize = Math.Max(8.5, size * scale),
                Foreground = L.B(fgHex),
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            if (size >= 36)
                TextOptions.SetTextFormattingMode(tb, TextFormattingMode.Ideal);
            host.Children.Add(tb);
            tile.Child = host;
            return tile;
        }

        public static BitmapImage DecodeBitmap(byte[] data)
        {
            if (data == null || data.Length == 0) return null;
            try
            {
                using (var ms = new MemoryStream(data))
                {
                    var img = new BitmapImage();
                    img.BeginInit();
                    img.CacheOption = BitmapCacheOption.OnLoad;
                    img.StreamSource = ms;
                    img.EndInit();
                    img.Freeze();
                    return img;
                }
            }
            catch { return null; }
        }

        // Convert any local or downloaded PNG/JPG/ICO/BMP bytes into a crisp <=128x128 PNG for KDBX storage
        public static byte[] NormalizeToPng(byte[] raw)
        {
            if (raw == null || raw.Length == 0)
                throw new ArgumentException("图片数据为空。");
            using (var ms = new MemoryStream(raw))
            {
                var decoder = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                if (decoder.Frames.Count == 0)
                    throw new ArgumentException("无法识别该图片格式。");
                // Pick largest frame (essential for multi-size .ico files!)
                BitmapSource frame = decoder.Frames.OrderByDescending(f => f.PixelWidth * f.PixelHeight).First();
                int target = Math.Min(128, Math.Max(frame.PixelWidth, frame.PixelHeight));
                if (target < 16) target = 64;
                double scale = Math.Min((double)target / frame.PixelWidth, (double)target / frame.PixelHeight);
                BitmapSource output = frame;
                if (Math.Abs(scale - 1.0) > 0.01 || frame.PixelWidth > 128 || frame.PixelHeight > 128)
                {
                    var dv = new DrawingVisual();
                    using (var dc = dv.RenderOpen())
                    {
                        double w = frame.PixelWidth * scale;
                        double h = frame.PixelHeight * scale;
                        dc.DrawImage(frame, new Rect((target - w) / 2.0, (target - h) / 2.0, w, h));
                    }
                    var rtb = new RenderTargetBitmap(target, target, 96, 96, PixelFormats.Pbgra32);
                    rtb.Render(dv);
                    rtb.Freeze();
                    output = rtb;
                }
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(output));
                using (var outMs = new MemoryStream())
                {
                    encoder.Save(outMs);
                    return outMs.ToArray();
                }
            }
        }

        // Explicit user-triggered online favicon fetcher (never runs automatically in background)
        public static Task<byte[]> FetchFaviconAsync(string siteUrl)
        {
            return Task.Run(delegate
            {
                string full = Book.Web(siteUrl);
                string host = Book.Host(full);
                if (string.IsNullOrEmpty(host))
                    throw new ArgumentException("请先为该网站填写有效的登录网址。");

                try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072 | SecurityProtocolType.Tls12; }
                catch { }

                var baseUri = new Uri("https://" + host + "/");
                var candidates = new List<string>
                {
                    "https://" + host + "/apple-touch-icon.png",
                    "https://" + host + "/apple-touch-icon-precomposed.png",
                    "https://" + host + "/favicon.ico"
                };

                // Also try discovering <link rel="icon" / "apple-touch-icon"> from homepage HTML
                try
                {
                    string html = DownloadString(baseUri.AbsoluteUri, 3500);
                    if (!string.IsNullOrEmpty(html))
                    {
                        foreach (Match m in Regex.Matches(html, @"<link\b[^>]*rel\s*=\s*[""'][^""']*icon[^""']*[""'][^>]*>", RegexOptions.IgnoreCase))
                        {
                            var hm = Regex.Match(m.Value, @"href\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase);
                            if (hm.Success)
                            {
                                Uri resolved;
                                if (Uri.TryCreate(baseUri, hm.Groups[1].Value.Trim(), out resolved) &&
                                    (resolved.Scheme == "https" || resolved.Scheme == "http"))
                                {
                                    if (!candidates.Contains(resolved.AbsoluteUri))
                                        candidates.Insert(0, resolved.AbsoluteUri);
                                }
                            }
                        }
                    }
                }
                catch { }

                // Also try root domain if subdomain (e.g. mail.163.com -> 163.com)
                var parts = host.Split('.');
                if (parts.Length >= 3)
                {
                    string apex = parts[parts.Length - 2] + "." + parts[parts.Length - 1];
                    candidates.Add("https://" + apex + "/apple-touch-icon.png");
                    candidates.Add("https://" + apex + "/favicon.ico");
                }

                foreach (string url in candidates)
                {
                    try
                    {
                        byte[] raw = DownloadBytes(url, 4000);
                        if (raw != null && raw.Length > 32)
                            return NormalizeToPng(raw);
                    }
                    catch { }
                }
                throw new InvalidOperationException("未能从 " + host + " 获取到可用图标，您可以选择本地图片或内置图标。");
            });
        }

        static HttpWebRequest MakeReq(string url, int timeoutMs)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) GridCoffer/" +
                typeof(SiteIcons).Assembly.GetName().Version.ToString(3);
            req.AllowAutoRedirect = true;
            req.MaximumAutomaticRedirections = 4;
            return req;
        }

        static byte[] DownloadBytes(string url, int timeoutMs)
        {
            var req = MakeReq(url, timeoutMs);
            using (var resp = (HttpWebResponse)req.GetResponse())
            {
                if (resp.StatusCode != HttpStatusCode.OK) return null;
                string ct = (resp.ContentType ?? "").ToLowerInvariant();
                if (ct.Contains("text/html") || ct.Contains("svg")) return null;
                using (var s = resp.GetResponseStream())
                using (var ms = new MemoryStream())
                {
                    var buf = new byte[8192];
                    int total = 0, read;
                    while ((read = s.Read(buf, 0, buf.Length)) > 0)
                    {
                        total += read;
                        if (total > 1024 * 1024) return null; // 1MB safety cap
                        ms.Write(buf, 0, read);
                    }
                    return ms.ToArray();
                }
            }
        }

        static string DownloadString(string url, int timeoutMs)
        {
            var req = MakeReq(url, timeoutMs);
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var s = resp.GetResponseStream())
            using (var sr = new StreamReader(s))
            {
                var buf = new char[24576];
                int n = sr.Read(buf, 0, buf.Length);
                return n > 0 ? new string(buf, 0, n) : "";
            }
        }
    }
}
