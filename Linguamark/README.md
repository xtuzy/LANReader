# LinguaMark

将原浏览器扩展 **LinguaMark** 的核心离线词库分析与免费网络补全翻译引擎移植为纯 C# Console 程序，**已完全移除所有 AI 大模型功能**。

## 核心功能

1. **分级词库加载 (`Services/GradedDictionary.cs`)**：
   - 解析原插件 `dicts/graded-vocab.json`（含 `core` 核心词、`irregulars` 不规则词形映射、`words` 分级词库及 `phrases` 短语词库）。
   - 支持形态学词形还原（`Lemmatize`）及多词/可分离动词短语识别（如 `"turn it down"` → `"turn down"`）。
2. **免费网络补全翻译 (`Services/FreeTranslator.cs`)**：
   - 移植原插件的免费翻译接口（`https://translate.googleapis.com/translate_a/single?client=gtx&sl=auto&tl=zh-CN&dt=t`），免 API Key，自动并发限流（最多 4 并发）、失败重试一次。
   - 仅对**本地词库未收录、且非固有名词**的生词发起网络查询，结果自动缓存至本地 `translation_cache.json`。
   - 若返回结果不含中文或与原词相同，自动跳过；网络不可达时优雅降级为纯本地词库模式，可通过 `--no-online` 主动关闭。
3. **固有名词过滤 (`Services/ArticleAnalyzer.cs`)**：
   - 自动识别并跳过人名、地名、机构名、品牌名、缩写及驼峰词（如 `Smith`、`Tokyo`、`Paris`、`NASA`、`iPhone`）。
   - 支持称谓前缀识别（`Mr.`、`Dr.`、`Prof.`、`Mount`、`Lake`、`St.` 等）、句中大写检测、跨段落专有名词记忆，以及对词库未收录的句首大写词自动按固有名词跳过。
4. **轻量级规则词性推断 (`Services/PosTagger.cs`)**：
   - 根据上下文推断词性，在多义词中优先选取贴合语境的简明中文释义。
5. **多种输入与输出方式**：
   - **直接命令行输入**：无需创建 `.txt` 文件，直接通过 `-t "英文段落"` 或直接传入含空格的字符串参数即可分析；也支持交互模式直接粘贴并回车结束。
   - **输出格式**：纯文本（`word(释义)`）、Markdown（`**word** *(释义)*` + 生词表）及 HTML（`<ruby>` 注音样式，网络补全词以绿色区分）。

## 快速运行

```bash
# 1. 直接在命令行分析英文段落（无需 txt 文件）
dotnet run -- -t "Dr. Smith visited Tokyo to study unprecedented algorithms and microsharding."

# 2. 省略 -t 直接传入英文句子
dotnet run -- "The unprecedented proliferation of generative algorithms surprised Alice in Paris."

# 3. 交互模式：直接运行后粘贴英文段落，按一次空行回车即可分析
dotnet run

# 4. 读取文件并输出带音标的 HTML
dotnet run -- -i sample_article.txt -l cet6 -f html --phonetic -o annotated.html

# 5. 纯离线模式（关闭网络补全翻译）
dotnet run -- -t "Some rare technical term." --no-online

# 6. 自定义免费翻译镜像地址（如网络无法直连 Google）
dotnet run -- -t "Some rare term." --translate-url https://your-mirror-domain
```
