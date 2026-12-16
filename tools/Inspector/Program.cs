// Inspector: a one-off exploration tool for Israeli price-transparency files.
// For every file under a folder it reports the container format, the text encoding,
// the element tree, the repeating "item" element and a few sample items.
// Usage: dotnet run --project tools/Inspector -- [folder]   (default: samples)

using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

// Hebrew output in the console, and support for legacy code pages such as windows-1255.
Console.OutputEncoding = Encoding.UTF8;
Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

var root = args.Length > 0 ? args[0] : "samples";
if (!Directory.Exists(root))
{
    Console.Error.WriteLine($"Folder not found: {Path.GetFullPath(root)}");
    return 1;
}

var summaries = new List<FileSummary>();

foreach (var path in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Order())
{
    var chain = Path.GetFileName(Path.GetDirectoryName(path)) ?? "?";
    var fileType = Inspector.GetFileType(Path.GetFileName(path));

    Console.WriteLine(new string('=', 100));
    Console.WriteLine($"FILE: {Path.GetRelativePath(root, path)}");
    Console.WriteLine(new string('=', 100));

    // One bad file must not stop the run: report the error and continue.
    try
    {
        var summary = Inspector.InspectFile(path, chain, fileType);
        summaries.Add(summary);
    }
    catch (Exception ex)
    {
        Console.WriteLine($"  ERROR: {ex.GetType().Name}: {ex.Message}");
        summaries.Add(new FileSummary(chain, fileType, Path.GetFileName(path), "?", "?", "ERROR", 0, "?", 0, false));
    }
    Console.WriteLine();
}

Inspector.PrintSummaryTable(summaries);
return 0;

/// <summary>One row of the final summary table.</summary>
record FileSummary(
    string Chain, string FileType, string FileName, string Container, string Encoding,
    string ItemElementB, int ItemCountB, string ItemElementA, int ItemCountA, bool Agree);

/// <summary>A single sample record: the item's leaf fields as (relative path, value) pairs.</summary>
class Capture
{
    public required string RootPath { get; init; }
    public List<(string Field, string Value)> Fields { get; } = [];
}

/// <summary>State for an element that is currently open while streaming.</summary>
class Frame
{
    public required string Path { get; init; }
    public bool HasChildElements { get; set; }
    public StringBuilder Text { get; } = new();
    public Capture? Capture { get; init; }
}

/// <summary>Everything collected in the single streaming pass over one XML document.</summary>
class AnalysisResult
{
    // Element paths in first-seen order, used to print the tree without duplicates.
    public List<string> OrderedPaths { get; } = [];
    public HashSet<string> SeenPaths { get; } = [];
    // How many times each path occurred (all elements, leaves included).
    public Dictionary<string, int> PathCounts { get; } = [];
    // How many times each path occurred as an element WITH child elements (a "record").
    public Dictionary<string, int> RecordCounts { get; } = [];
    // Up to 3 sample records per path.
    public Dictionary<string, List<Capture>> Samples { get; } = [];
    // Occurrences per local element name, case-insensitive (used by option A).
    public Dictionary<string, int> NameCounts { get; } = new(StringComparer.OrdinalIgnoreCase);

    public int ItemCodeTotal { get; set; }
    public int ItemCodeInvalid { get; set; }
    public List<string> ItemCodeInvalidExamples { get; } = [];
}

static class Inspector
{
    const int SampleCount = 3;
    const int InvalidExampleCount = 5;

    // Option A: the expected item element per file type, by convention.
    static readonly Dictionary<string, string> ExpectedItemElement = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Price"] = "Item",
        ["PriceFull"] = "Item",
        ["Promo"] = "Promotion",
        ["PromoFull"] = "Promotion",
        ["Stores"] = "Store",
    };

    static readonly Regex ThirteenDigits = new(@"^\d{13}$", RegexOptions.Compiled);
    static readonly Regex DeclaredEncoding = new(@"encoding\s*=\s*[""']([^""']+)[""']", RegexOptions.Compiled);

    /// <summary>"PriceFull7290055700007-001-..." -> "PriceFull" (the letters before the first digit).</summary>
    public static string GetFileType(string fileName)
    {
        var match = Regex.Match(fileName, @"^[A-Za-z]+");
        return match.Success ? match.Value : "?";
    }

    public static FileSummary InspectFile(string path, string chain, string fileType)
    {
        var container = DetectContainer(path);
        Console.WriteLine($"  Container : {container}");

        // First open: read only the beginning of the XML to detect the encoding.
        string encoding;
        using (var stream = OpenXmlStream(path, container))
        {
            encoding = DetectEncoding(stream);
        }
        Console.WriteLine($"  Encoding  : {encoding}");

        // Second open: one streaming pass over the whole document.
        AnalysisResult result;
        using (var stream = OpenXmlStream(path, container))
        {
            result = Analyze(stream);
        }

        // Option B: the path that occurs most often as an element with children.
        var (itemPathB, itemCountB) = ("(none)", 0);
        if (result.RecordCounts.Count > 0)
        {
            var best = result.RecordCounts.MaxBy(kv => kv.Value);
            (itemPathB, itemCountB) = (best.Key, best.Value);
        }
        var itemNameB = itemPathB.Split('/')[^1];

        // Option A: the conventional name for this file type, counted anywhere in the document.
        var itemNameA = ExpectedItemElement.GetValueOrDefault(fileType, "(unknown type)");
        var itemCountA = result.NameCounts.GetValueOrDefault(itemNameA);

        var agree = string.Equals(itemNameA, itemNameB, StringComparison.OrdinalIgnoreCase) && itemCountA == itemCountB;

        PrintTree(result);
        PrintItemDetection(itemPathB, itemCountB, itemNameA, itemCountA, agree);
        PrintSamples(result, itemPathB);
        PrintItemCodeCheck(result);

        return new FileSummary(chain, fileType, Path.GetFileName(path), container, encoding,
            itemNameB, itemCountB, itemNameA, itemCountA, agree);
    }

    /// <summary>Identify the container by its magic bytes, not by the file extension.</summary>
    static string DetectContainer(string path)
    {
        Span<byte> head = stackalloc byte[4];
        using var fs = File.OpenRead(path);
        var read = fs.Read(head);

        if (read >= 2 && head[0] == 0x1F && head[1] == 0x8B) return "gzip";
        if (read >= 4 && head[0] == 0x50 && head[1] == 0x4B && head[2] == 0x03 && head[3] == 0x04) return "zip";
        return "plain";
    }

    /// <summary>Return a stream of the raw (decompressed) XML bytes.</summary>
    static Stream OpenXmlStream(string path, string container)
    {
        var fs = File.OpenRead(path);
        switch (container)
        {
            case "gzip":
                // GZipStream owns fs and disposes it together with itself.
                return new GZipStream(fs, CompressionMode.Decompress);
            case "zip":
                // A ZIP entry stream lives only as long as its archive, so copy the first entry to memory.
                using (var archive = new ZipArchive(fs, ZipArchiveMode.Read))
                {
                    var entry = archive.Entries.FirstOrDefault(e => e.Length > 0)
                        ?? throw new InvalidDataException("ZIP archive has no entries.");
                    var memory = new MemoryStream();
                    using (var entryStream = entry.Open()) entryStream.CopyTo(memory);
                    memory.Position = 0;
                    return memory;
                }
            default:
                return fs;
        }
    }

    /// <summary>Detect encoding from the BOM and from the XML declaration, and report both.</summary>
    static string DetectEncoding(Stream stream)
    {
        var buffer = new byte[512];
        var read = 0;
        // Decompression streams may return fewer bytes than asked; keep reading until full or EOF.
        while (read < buffer.Length)
        {
            var n = stream.Read(buffer, read, buffer.Length - read);
            if (n == 0) break;
            read += n;
        }
        var head = buffer.AsSpan(0, read);

        string bom; Encoding textEncoding; int bomLength;
        if (head.StartsWith(new byte[] { 0xFF, 0xFE })) { bom = "UTF-16 LE (BOM)"; textEncoding = Encoding.Unicode; bomLength = 2; }
        else if (head.StartsWith(new byte[] { 0xFE, 0xFF })) { bom = "UTF-16 BE (BOM)"; textEncoding = Encoding.BigEndianUnicode; bomLength = 2; }
        else if (head.StartsWith(new byte[] { 0xEF, 0xBB, 0xBF })) { bom = "UTF-8 (BOM)"; textEncoding = Encoding.UTF8; bomLength = 3; }
        else { bom = "no BOM"; textEncoding = Encoding.UTF8; bomLength = 0; }

        // Decode the first bytes just enough to read <?xml ... encoding="..."?>.
        var text = textEncoding.GetString(head[bomLength..]);
        var declMatch = DeclaredEncoding.Match(text);
        var declared = declMatch.Success ? declMatch.Groups[1].Value : "(none)";

        return $"{bom}, declared={declared}";
    }

    /// <summary>Single forward-only pass with XmlReader: tree, counts, samples and ItemCode check.</summary>
    static AnalysisResult Analyze(Stream stream)
    {
        var result = new AnalysisResult();
        var stack = new Stack<Frame>();

        // XmlReader detects the encoding itself (BOM first, then the declaration).
        var settings = new XmlReaderSettings { IgnoreComments = true, IgnoreWhitespace = true, DtdProcessing = DtdProcessing.Ignore };
        using var reader = XmlReader.Create(stream, settings);

        while (reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                {
                    if (stack.TryPeek(out var parent)) parent.HasChildElements = true;

                    var path = parent is null ? reader.LocalName : $"{parent.Path}/{reader.LocalName}";
                    RegisterPath(result, path);
                    result.NameCounts[reader.LocalName] = result.NameCounts.GetValueOrDefault(reader.LocalName) + 1;

                    // Start a capture for the first few occurrences of every path.
                    // We don't know yet whether it's a record or a leaf; leaves are simply discarded later.
                    result.Samples.TryGetValue(path, out var samples);
                    var capture = (samples?.Count ?? 0) < SampleCount ? new Capture { RootPath = path } : null;

                    var frame = new Frame { Path = path, Capture = capture };

                    // Attributes are reported as "@name" pseudo-fields.
                    if (reader.HasAttributes)
                    {
                        frame.HasChildElements = true;
                        while (reader.MoveToNextAttribute())
                        {
                            var attrPath = $"{path}/@{reader.LocalName}";
                            RegisterPath(result, attrPath);
                            AddFieldToCaptures(stack, capture, path, attrPath, reader.Value);
                        }
                        reader.MoveToElement();
                    }

                    // <Tag/> produces no EndElement event, so close it right away.
                    if (reader.IsEmptyElement) CloseElement(result, stack, frame);
                    else stack.Push(frame);
                    break;
                }
                case XmlNodeType.Text:
                case XmlNodeType.CDATA:
                    if (stack.TryPeek(out var current)) current.Text.Append(reader.Value);
                    break;
                case XmlNodeType.EndElement:
                    CloseElement(result, stack, stack.Pop());
                    break;
            }
        }
        return result;
    }

    static void RegisterPath(AnalysisResult result, string path)
    {
        if (result.SeenPaths.Add(path)) result.OrderedPaths.Add(path);
        result.PathCounts[path] = result.PathCounts.GetValueOrDefault(path) + 1;
    }

    /// <summary>Called when an element ends (the frame is no longer on the stack).</summary>
    static void CloseElement(AnalysisResult result, Stack<Frame> stack, Frame frame)
    {
        if (frame.HasChildElements)
        {
            // A record: count it and keep its sample.
            result.RecordCounts[frame.Path] = result.RecordCounts.GetValueOrDefault(frame.Path) + 1;
            if (frame.Capture is not null)
            {
                if (!result.Samples.TryGetValue(frame.Path, out var list)) result.Samples[frame.Path] = list = [];
                list.Add(frame.Capture);
            }
            return;
        }

        // A leaf: its text is a field value for every open ancestor capture.
        var value = frame.Text.ToString().Trim();
        AddFieldToCaptures(stack, null, null, frame.Path, value);

        if (frame.Path.EndsWith("/ItemCode", StringComparison.OrdinalIgnoreCase))
        {
            result.ItemCodeTotal++;
            if (!ThirteenDigits.IsMatch(value))
            {
                result.ItemCodeInvalid++;
                if (result.ItemCodeInvalidExamples.Count < InvalidExampleCount)
                    result.ItemCodeInvalidExamples.Add($"\"{value}\"");
            }
        }
    }

    /// <summary>Add a field to every capture currently open on the stack (and optionally one more not yet pushed).</summary>
    static void AddFieldToCaptures(Stack<Frame> stack, Capture? extra, string? extraPath, string fieldPath, string value)
    {
        if (extra is not null) extra.Fields.Add((fieldPath[(extraPath!.Length + 1)..], value));
        foreach (var f in stack)
        {
            if (f.Capture is not null)
                f.Capture.Fields.Add((fieldPath[(f.Path.Length + 1)..], value));
        }
    }

    static void PrintTree(AnalysisResult result)
    {
        Console.WriteLine("  Element tree (path occurrences in brackets):");
        foreach (var path in result.OrderedPaths)
        {
            var depth = path.Count(c => c == '/');
            var name = path.Split('/')[^1];
            Console.WriteLine($"    {new string(' ', depth * 2)}{name}  [{result.PathCounts[path]}]");
        }
    }

    static void PrintItemDetection(string pathB, int countB, string nameA, int countA, bool agree)
    {
        Console.WriteLine();
        Console.WriteLine($"  Item element (B, auto)    : {pathB}  -> {countB} items");
        Console.WriteLine($"  Item element (A, by type) : {nameA}  -> {countA} items");
        Console.WriteLine($"  A and B agree             : {(agree ? "YES" : "NO")}");
    }

    static void PrintSamples(AnalysisResult result, string itemPath)
    {
        Console.WriteLine();
        if (!result.Samples.TryGetValue(itemPath, out var samples)) return;
        for (var i = 0; i < samples.Count; i++)
        {
            Console.WriteLine($"  Sample item #{i + 1}:");
            foreach (var (field, value) in samples[i].Fields)
                Console.WriteLine($"    {field,-40} = {value}");
        }
    }

    static void PrintItemCodeCheck(AnalysisResult result)
    {
        Console.WriteLine();
        if (result.ItemCodeTotal == 0)
        {
            Console.WriteLine("  ItemCode check: no ItemCode elements in this file.");
            return;
        }
        Console.WriteLine($"  ItemCode check: {result.ItemCodeInvalid} of {result.ItemCodeTotal} are NOT exactly 13 digits"
            + (result.ItemCodeInvalid > 0 ? $"  e.g. {string.Join(", ", result.ItemCodeInvalidExamples)}" : ""));
    }

    public static void PrintSummaryTable(List<FileSummary> rows)
    {
        Console.WriteLine(new string('=', 100));
        Console.WriteLine("SUMMARY");
        Console.WriteLine(new string('=', 100));

        string[] headers = ["Chain", "Type", "Compression", "Encoding", "Item (B)", "Count (B)", "Item (A)", "Count (A)", "A=B"];
        var table = rows.Select(r => new[]
        {
            r.Chain, r.FileType, r.Container, r.Encoding,
            r.ItemElementB, r.ItemCountB.ToString(), r.ItemElementA, r.ItemCountA.ToString(), r.Agree ? "yes" : "NO",
        }).ToList();

        // Column width = the longest value in the column (header included).
        var widths = headers.Select((h, i) => Math.Max(h.Length, table.Count == 0 ? 0 : table.Max(row => row[i].Length))).ToArray();

        string Line(string[] cells) => string.Join(" | ", cells.Select((c, i) => c.PadRight(widths[i])));
        Console.WriteLine(Line(headers));
        Console.WriteLine(string.Join("-+-", widths.Select(w => new string('-', w))));
        foreach (var row in table) Console.WriteLine(Line(row));
    }
}
