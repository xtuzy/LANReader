using System.Text;
using Linguamark.Models;
using Linguamark.Services;

Console.OutputEncoding = Encoding.UTF8;
Console.InputEncoding = Encoding.UTF8;

string? inputPath = null;
string? inlineText = null;
string? outputPath = null;
string? dictPath = null;
var options = new AnalyzerOptions();

for (int i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "-i":
        case "--input":
            if (i + 1 < args.Length) inputPath = args[++i];
            break;
        case "-t":
        case "--text":
            if (i + 1 < args.Length) inlineText = args[++i];
            break;
        case "-o":
        case "--output":
            if (i + 1 < args.Length) outputPath = args[++i];
            break;
        case "-d":
        case "--dict":
            if (i + 1 < args.Length) dictPath = args[++i];
            break;
        case "-l":
        case "--level":
            if (i + 1 < args.Length)
            {
                options.Level = args[++i].ToLowerInvariant() switch
                {
                    "beginner" => VocabLevel.Beginner,
                    "cet4" => VocabLevel.Cet4,
                    "cet6" => VocabLevel.Cet6,
                    "ielts" => VocabLevel.Ielts,
                    "gre" => VocabLevel.Gre,
                    _ => VocabLevel.Cet4
                };
            }
            break;
        case "--density":
            if (i + 1 < args.Length)
            {
                options.Density = args[++i].ToLowerInvariant() switch
                {
                    "sparse" => GlossDensity.Sparse,
                    "off" => GlossDensity.Off,
                    _ => GlossDensity.Standard
                };
            }
            break;
        case "-f":
        case "--format":
            if (i + 1 < args.Length)
            {
                options.Format = args[++i].ToLowerInvariant() switch
                {
                    "md" or "markdown" => OutputFormat.Markdown,
                    "html" => OutputFormat.Html,
                    _ => OutputFormat.Text
                };
            }
            break;
        case "--online":
            options.EnableOnlineFallback = true;
            break;
        case "--no-online":
            options.EnableOnlineFallback = false;
            break;
        case "--translate-url":
            if (i + 1 < args.Length) options.TranslateBaseUrl = args[++i];
            break;
        case "--no-cache":
            options.UseTranslationCache = false;
            break;
        case "--no-phrases":
            options.EnablePhraseRecognition = false;
            break;
        case "--phonetic":
            options.IncludePhonetic = true;
            break;
        case "--no-vocab-list":
            options.IncludeVocabTable = false;
            break;
        case "--all-occurrences":
            options.DedupePerParagraph = false;
            break;
        case "-h":
        case "--help":
            PrintUsage();
            return 0;
        default:
            if (!args[i].StartsWith('-') && inputPath == null && inlineText == null)
            {
                // Auto-detect: existing file path -> input file; otherwise treat as direct English text
                if (File.Exists(args[i]))
                    inputPath = args[i];
                else if (args[i].Contains(' '))
                    inlineText = args[i];
                else
                    inputPath = args[i];
            }
            break;
    }
}

string resolvedDict = dictPath ?? FindDefaultDictPath();
if (!File.Exists(resolvedDict))
{
    Console.Error.WriteLine($"[错误] 未找到词典文件: {resolvedDict}");
    Console.Error.WriteLine("请确保 dicts/graded-vocab.json 存在，或通过 --dict 指定路径。");
    return 1;
}

var dict = new GradedDictionary();
dict.LoadFromFile(resolvedDict);

string articleText;
if (!string.IsNullOrEmpty(inlineText))
{
    articleText = inlineText;
}
else if (!string.IsNullOrEmpty(inputPath))
{
    if (!File.Exists(inputPath))
    {
        Console.Error.WriteLine($"[错误] 输入文件不存在: {inputPath}");
        Console.Error.WriteLine("如需直接分析英文段落，请使用: -t \"Your English paragraph...\"");
        return 1;
    }
    articleText = await File.ReadAllTextAsync(inputPath, Encoding.UTF8);
}
else if (Console.IsInputRedirected)
{
    articleText = await Console.In.ReadToEndAsync();
}
else
{
    Console.WriteLine($"LinguaMark Console 已加载词典（单词: {dict.WordCount}, 短语: {dict.PhraseCount}, 核心词: {dict.CoreCount}）");
    Console.WriteLine($"网络补充翻译: {(options.EnableOnlineFallback ? "已开启" : "已关闭")} | 固有名词过滤: 已开启");
    Console.WriteLine("请直接粘贴或输入英文段落，连续输入两次回车（空行）即可开始分析：");

    var sb = new StringBuilder();
    string? line;
    int emptyCount = 0;
    while ((line = Console.ReadLine()) != null)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            emptyCount++;
            if (sb.Length > 0 && emptyCount >= 1)
                break;
            continue;
        }
        emptyCount = 0;
        sb.AppendLine(line);
    }
    articleText = sb.ToString();
}

if (string.IsNullOrWhiteSpace(articleText))
{
    Console.Error.WriteLine("[提示] 输入文本为空。使用 --help 查看命令行用法。");
    return 1;
}

FreeTranslator? translator = options.EnableOnlineFallback
    ? new FreeTranslator(options.TranslateBaseUrl, options.TargetLang, options.UseTranslationCache)
    : null;

var analyzer = new ArticleAnalyzer(dict, translator);
var result = await analyzer.AnalyzeAsync(articleText, options);

if (translator != null && translator.NetworkUnavailable)
{
    Console.Error.WriteLine($"[提示] 无法连接免费网络翻译接口 ({translator.LastError})，已仅使用本地词库完成分析。");
}

if (!string.IsNullOrEmpty(outputPath))
{
    await File.WriteAllTextAsync(outputPath, result.AnnotatedText, Encoding.UTF8);
    Console.WriteLine($"分析完成！总词数: {result.TotalWordCount}，识别生词/短语: {result.AllOccurrences.Count}，插入释义: {result.InsertedGlosses.Count}，网络补充翻译: {result.OnlineTranslatedCount}");
    Console.WriteLine($"已保存至: {outputPath}");
}
else
{
    Console.WriteLine(result.AnnotatedText);
}

return 0;

static string FindDefaultDictPath()
{
    string baseDir = AppContext.BaseDirectory;
    string[] candidates =
    [
        Path.Combine(baseDir, "dicts", "graded-vocab.json"),
        Path.Combine(baseDir, "dicts", "graded-vocab-hot.json"),
        Path.Combine(Directory.GetCurrentDirectory(), "dicts", "graded-vocab.json"),
        Path.Combine(Directory.GetCurrentDirectory(), "dicts", "graded-vocab-hot.json")
    ];
    return candidates.FirstOrDefault(File.Exists) ?? candidates[0];
}

static void PrintUsage()
{
    Console.WriteLine("""
LinguaMark Console - 英语文章分析与分级生词翻译工具（本地词库 + 免费网络补全，无 AI 依赖）

用法:
  LinguamarkConsole [选项] [输入文件路径 | "英文段落"]

输入方式（任选其一，无需强制 txt 文件）:
  -t, --text <text>      直接在命令行传入要分析的英文段落
  -i, --input <path>     输入英文文章文件路径
  管道 / 交互输入         支持 echo "..." | dotnet run 或直接运行后粘贴英文并回车结束

常用选项:
  -o, --output <path>    输出文件路径（不指定则打印到控制台）
  -d, --dict <path>      指定词典 JSON 路径（默认自动查找 dicts/graded-vocab.json）
  -l, --level <level>    当前英语水平，高于该水平的词将标注释义：
                         beginner | cet4 (默认) | cet6 | ielts | gre
      --density <mode>   标注密度：standard (默认，每段首次出现) | sparse (每15词约1个) | off
  -f, --format <fmt>     输出格式：text (默认: word(释义)) | markdown | html (带 <ruby> 标签)
      --online           启用免费网络翻译补全词库未收录的生词（默认开启）
      --no-online        禁用网络翻译，仅使用本地词库
      --translate-url    自定义免费翻译接口地址（默认 https://translate.googleapis.com）
      --no-cache         不使用本地 translation_cache.json 缓存
      --phonetic         在行内释义前附带音标
      --no-phrases       禁用多词短语/动词短语识别
      --all-occurrences  同一段落内重复出现的生词也全部标注（默认每段仅标注首次）
      --no-vocab-list    不在文末附加生词汇总表
  -h, --help             显示帮助信息

示例:
  dotnet run -- -t "Dr. Smith visited Tokyo to study unprecedented algorithms and microsharding."
  dotnet run -- "The unprecedented proliferation of technology surprised Alice in Paris."
  dotnet run -- -i sample_article.txt -l cet6 -f html -o output.html --phonetic
  dotnet run -- -t "Some rare technical term." --no-online
""");
}
