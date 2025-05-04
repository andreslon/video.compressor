using FFMpegCore;
using FFMpegCore.Enums;

while (true)
{
    string inputFolderPath = string.Empty;
    do
    {
        Console.Write("Input Folder Path:");
        inputFolderPath = Console.ReadLine();
    } while (string.IsNullOrEmpty(inputFolderPath));

    DirectoryInfo inputFolderDirectory = new DirectoryInfo(inputFolderPath);

    Console.WriteLine("Starting Compression...");
    ProcessFolder(inputFolderDirectory);
    Console.WriteLine("Finished Compression...");
}

void ProcessFolder(DirectoryInfo Folder)
{
    Console.WriteLine($"Processing {Folder.Name}");
    string inputPath = Folder.FullName, outputPath = $"{inputPath}_NEW";
    if (!inputPath.Contains("NEW"))
        ProcessFiles(Folder.GetFiles(), outputPath);

    foreach (var childFolder in Folder.GetDirectories())
        ProcessFolder(childFolder);
}

void ProcessFiles(FileInfo[] fileInfos, string outputPath)
{
    Directory.CreateDirectory(outputPath);
    VideoSize quality = VideoSize.Original;
    Console.WriteLine("Select Quality:");
    Console.Write("  0:Original | 1:HD (720) | 2:FullHD (1024) = ");
    switch (Console.ReadLine().ToString())
    {
        case "1":
            quality = VideoSize.Hd;
            break;
        case "2":
            quality = VideoSize.FullHd;
            break;
        default:
            quality = VideoSize.Original;
            break;
    }
    foreach (var file in fileInfos)
    {
        try
        { 
            string input = file.FullName;
            string inputName = file.Name;
            if (file.FullName.ToLower().Contains(".mov"))
            {
                string newInput = input.Replace(".mov", ".mp4").Replace(".MOV", ".mp4");
                inputName= inputName.Replace(".mov", ".mp4").Replace(".MOV", ".mp4");
                File.Move(input, newInput); 
                File.Delete(input); 
                input= newInput;
            }
            string output = $"{outputPath}\\{inputName}";
            Console.WriteLine($"Converting {inputName}");
            Convert(input, output, quality);
            File.Delete(input);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"ERROR Converting {file.Name}");
        }
    }
}

void Convert(string input, string output, VideoSize quality)
{
    FFMpeg.Convert(
          input,
          output,
          VideoType.Mp4,
          Speed.Medium,
          quality,
          AudioQuality.Low,
         true
         ); 
}