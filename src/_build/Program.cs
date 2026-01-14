using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using NuGet.Common;
using NuGet.Protocol;
using NuGet.Protocol.Core.Types;
using NuGet.Versioning;
using Quick.Build;
using SharpCompress.Archives;
using YiQiDong.Core;

var appFolder = QbFolder.GetAppFolder();
if (appFolder == Environment.CurrentDirectory)
    Environment.CurrentDirectory = Path.GetFullPath("../../../../../");

//准备目录变量
var baseFolder = Environment.CurrentDirectory;

if (!Directory.Exists("bin"))
    Directory.CreateDirectory("bin");

var Id = "dotMemory-tools";
var PackageIdPrefix = "JetBrains.dotMemory.Console";
var Version = "2022.3.3";
var extractionOptions = new SharpCompress.Common.ExtractionOptions()
{
    ExtractFullPath = true,
    Overwrite = true,
    PreserveFileTime = true
};

SourceRepository repository = Repository.Factory.GetCoreV3("https://api.nuget.org/v3/index.json");
FindPackageByIdResource resource = repository.GetResourceAsync<FindPackageByIdResource>().Result;

var archDict = new Dictionary<string, string>()
{
    ["win-x86"] = "windows-x86",
    ["win-x64"] = "windows-x64",
    ["linux-x64"] = "linux-x64",
    ["linux-arm64"] = "linux-arm64",
    ["linux-arm"] = "linux-arm",
    ["osx-x64"] = "macos-x64",
    ["osx-arm64"] = "macos-arm64"
};
Console.WriteLine("请选择打包架构(一个都不勾选代表全选)：");
var selectArchs = QbSelect.MultiSelect(archDict.ToArray(), selectedForegroundColor: ConsoleColor.Green);
if (selectArchs == null || selectArchs.Length == 0)
    selectArchs = archDict.Keys.ToArray();

foreach (var arch in selectArchs)
{
    Console.WriteLine($"正在打包[{arch}]...");
    var packageId = $"{PackageIdPrefix}.{archDict[arch]}";
    var packageVersion = new NuGetVersion(Version);

    var tmpFileName = Path.Combine("bin", $"{packageId}_{Version}.bin");
    var tmpFolder = Path.Combine("bin", $"{Id}-{Version}-{arch}");
    if (Directory.Exists(tmpFolder))
        Directory.Delete(tmpFolder, true);
    Directory.CreateDirectory(tmpFolder);
    try
    {
        Console.WriteLine($"正在下载[{tmpFileName}]...");
        using (var fileStream = File.Create(tmpFileName))
            resource.CopyNupkgToStreamAsync(
                packageId,
                packageVersion,
                fileStream,
                new SourceCacheContext(),
                NullLogger.Instance,
                CancellationToken.None).Wait();
        Console.WriteLine($"文件[{tmpFileName}]下载完成，正在解压...");
        using (var archive = SharpCompress.Archives.Zip.ZipArchive.Open(tmpFileName))
            archive.WriteToDirectory(tmpFolder, extractionOptions);

        Console.WriteLine($"正在打包易启动运行库文件...");
        //生成元信息文件
        var metaObj = new YiQiDong.Core.Protocol.V1.Model.RuntimeInfo()
        {
            Id = $"{Id}-{Version}",
            Name = Id,
            Version = Version,
            BuildTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            Description = "The dotTrace console tool lets you start a profiling session and get performance snapshots from the command line.",
            Platform = new[] { arch },
            Environment = new Dictionary<string, string>()
            {
                ["DOTTRACE_ROOT"] = "$RUNTIME_DIR",
            },
            Path = ["$RUNTIME_DIR"],
            ExecuteFiles = [
                "$RUNTIME_DIR/dottrace",
                "$RUNTIME_DIR/runtime-dotnet.sh",
                "$RUNTIME_DIR/" + arch +"/dotnet/dotnet"],
            TestCommand = new Dictionary<string, string[]>()
            {
                ["帮助"] = ["dottrace"]
            }
        };
        if (arch.StartsWith("win-"))
                metaObj.ExecuteFiles = [];

        var publishFolder = Path.Combine(tmpFolder, "tools");
        var metaFile = Path.Combine(publishFolder, Consts.RUNTIME_META_FILE);
        File.WriteAllText(metaFile, JsonSerializer.Serialize(metaObj, new JsonSerializerOptions()
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            WriteIndented = true,
        }), Encoding.UTF8);
        //打包
        using (var archive2 = SharpCompress.Archives.Zip.ZipArchive.Create())
        {
            archive2.AddAllFromDirectory(publishFolder);
            archive2.SaveTo($"bin/{Id}-{Version}-{arch}_{DateTime.Now.ToString("yyyyMMddHHmmss")}.yrt",
                new SharpCompress.Writers.WriterOptions(SharpCompress.Common.CompressionType.LZMA));
        }
    }
    catch
    {
        throw;
    }
    finally
    {
        if (Directory.Exists(tmpFolder))
            Directory.Delete(tmpFolder, true);
        if (File.Exists(tmpFileName))
            File.Delete(tmpFileName);
    }
}

//打开窗口
QbGui.OpenFolder("bin");
