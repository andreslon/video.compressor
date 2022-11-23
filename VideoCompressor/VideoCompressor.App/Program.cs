using FFMpegCore;
using FFMpegCore.Enums;

string path = "D:\\test";
DirectoryInfo d = new DirectoryInfo(path);

Console.WriteLine("Starting Compression...");

foreach (var file in d.GetFiles())
{
    try
    {
        string input = file.FullName;
        string output = $"{path}\\output\\{file.Name}";
        Console.WriteLine($"Converting {file.Name}");
        Convert(input, output);
        file.Delete();
    }
    catch (Exception ex)
    {
        throw;
    }

}
Console.WriteLine("Finished Compression...");

void Convert(string input, string output)
{

    FFMpeg.Convert(
          input,
          output,
          VideoType.Mp4,
          Speed.Medium,
          VideoSize.FullHd,
          AudioQuality.Low,
         true
         );
}

