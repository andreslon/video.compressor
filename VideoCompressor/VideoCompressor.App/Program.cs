using FFMpegCore;
using FFMpegCore.Enums;
using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Collections.Generic;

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
            
            // Sanitize filename if it's too long
            if (inputName.Length > 50)
            {
                string extension = Path.GetExtension(inputName);
                string newName = SanitizeFileName(inputName.Substring(0, Math.Min(45, inputName.Length))) + extension;
                string newPath = Path.Combine(file.DirectoryName, newName);
                
                Console.WriteLine($"Renaming long filename: {inputName} -> {newName}");
                File.Copy(input, newPath);
                File.Delete(input);
                
                input = newPath;
                inputName = newName;
            }
            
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
            Console.WriteLine($"ERROR Converting {file.Name}: {ex.Message}");
        }
    }
}

// Sanitize filename by removing invalid characters and truncating if needed
string SanitizeFileName(string fileName)
{
    // Remove invalid characters
    string invalidChars = Regex.Escape(new string(Path.GetInvalidFileNameChars()));
    string invalidRegex = string.Format(@"[{0}]", invalidChars);
    fileName = Regex.Replace(fileName, invalidRegex, "");
    
    // Remove multiple spaces
    fileName = Regex.Replace(fileName, @"\s+", " ");
    
    // Truncate if still too long
    if (fileName.Length > 50)
    {
        fileName = fileName.Substring(0, 50);
    }
    
    return fileName.Trim();
}

void Convert(string input, string output, VideoSize quality)
{
    try
    {
        Console.WriteLine($"Starting conversion of {Path.GetFileName(input)}...");
        
        // First try using the FFMpegCore library
        FFMpeg.Convert(
            input,
            output,
            VideoType.Mp4,
            Speed.Medium,
            quality,
            AudioQuality.Low,
            true
        );
        
        Console.WriteLine($"Successfully converted {Path.GetFileName(input)} using FFMpegCore");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Error with FFMpegCore: {ex.Message}");
        Console.WriteLine("Attempting direct FFmpeg process...");
        
        try
        {
            int width = 0, height = 0;
            
            switch (quality)
            {
                case VideoSize.Hd:
                    width = 1280;
                    height = 720;
                    break;
                case VideoSize.FullHd:
                    width = 1920;
                    height = 1080;
                    break;
                default:
                    // Original size
                    break;
            }
            
            // Fix quotes in file paths
            string safeInput = input.Replace("\"", "\\\"");
            string safeOutput = output.Replace("\"", "\\\"");
            
            // Simpler command line approach
            string args = $"-i \"{safeInput}\" -c:v libx264 -preset medium -c:a aac -b:a 128k";
            
            if (width > 0 && height > 0)
            {
                args += $" -vf scale={width}:{height}";
            }
            
            args += $" \"{safeOutput}\"";
            
            Console.WriteLine($"Running: ffmpeg {args}");
            
            var process = new System.Diagnostics.Process
            {
                StartInfo = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "ffmpeg",
                    Arguments = args,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = false
                }
            };
            
            var outputBuilder = new System.Text.StringBuilder();
            var errorBuilder = new System.Text.StringBuilder();
            
            process.OutputDataReceived += (sender, e) => {
                if (!string.IsNullOrEmpty(e.Data))
                {
                    outputBuilder.AppendLine(e.Data);
                }
            };
            
            process.ErrorDataReceived += (sender, e) => {
                if (!string.IsNullOrEmpty(e.Data))
                {
                    errorBuilder.AppendLine(e.Data);
                }
            };
            
            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            process.WaitForExit();
            
            if (process.ExitCode != 0)
            {
                Console.WriteLine($"FFmpeg process failed with exit code {process.ExitCode}");
                Console.WriteLine($"Error output: {errorBuilder}");
                throw new Exception($"FFmpeg exited with code {process.ExitCode}");
            }
            
            Console.WriteLine($"Successfully converted {Path.GetFileName(input)} using direct FFmpeg");
        }
        catch (Exception ffmpegEx)
        {
            Console.WriteLine($"Direct FFmpeg process failed: {ffmpegEx.Message}");
            throw new Exception($"Failed to convert video after multiple attempts: {ex.Message}, then: {ffmpegEx.Message}");
        }
    }
}