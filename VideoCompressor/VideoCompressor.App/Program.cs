using FFMpegCore;
using FFMpegCore.Enums;
using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

// Definición de clase para las opciones de procesamiento
class ProcessingOptions
{
    public bool ProcessVideos { get; set; } = true;
    public bool ProcessImages { get; set; } = true;
    public bool PreserveResolution { get; set; } = true;
    public string OutputDirectorySuffix { get; set; } = "_Compressed";
    public int CompressionLevel { get; set; } = 2; // 1=ligera, 2=media, 3=fuerte
}

class Program
{
    // Variables globales para configuración
    static string[] SupportedVideoExtensions = { ".mp4", ".mov", ".avi", ".mkv", ".wmv", ".flv" };
    static string[] SupportedImageExtensions = { ".jpg", ".jpeg", ".png", ".bmp", ".gif" };
    
    static void Main()
    {
        while (true)
        {
            string inputFolderPath = string.Empty;
            do
            {
                Console.Write("Input Folder Path: ");
                inputFolderPath = Console.ReadLine();
            } while (string.IsNullOrEmpty(inputFolderPath));

            DirectoryInfo inputFolderDirectory = new DirectoryInfo(inputFolderPath);

            Console.WriteLine("Starting Compression...");
            var options = new ProcessingOptions
            {
                ProcessVideos = true,
                ProcessImages = true,
                PreserveResolution = true,
                OutputDirectorySuffix = "_Compressed"
            };
            
            ProcessFolder(inputFolderDirectory, options);
            Console.WriteLine("Finished Compression...");
        }
    }
    
    static void ProcessFolder(DirectoryInfo folder, ProcessingOptions options)
    {
        Console.WriteLine($"Processing {folder.Name}");
        string inputPath = folder.FullName;
        string outputPath = $"{inputPath}{options.OutputDirectorySuffix}";
        
        // Evitar procesar carpetas ya comprimidas
        if (!inputPath.Contains("_NEW") && !inputPath.Contains("_Compressed"))
        {
            ProcessFilesInFolder(folder, outputPath, options);
        }

        // Procesar subcarpetas recursivamente
        foreach (var childFolder in folder.GetDirectories())
        {
            ProcessFolder(childFolder, options);
        }
    }
    
    static void ProcessFilesInFolder(DirectoryInfo folder, string outputPath, ProcessingOptions options)
    {
        Directory.CreateDirectory(outputPath);
        var files = folder.GetFiles();
        
        if (files.Length == 0)
        {
            Console.WriteLine($"No files found in {folder.Name}");
            return;
        }
        
        Console.WriteLine($"Found {files.Length} files in {folder.Name}");
        
        // Procesar videos
        if (options.ProcessVideos)
        {
            var videoFiles = files.Where(f => SupportedVideoExtensions.Contains(f.Extension.ToLower())).ToArray();
            if (videoFiles.Length > 0)
            {
                Console.WriteLine($"Processing {videoFiles.Length} video files");
                ProcessVideoFiles(videoFiles, outputPath, options);
            }
        }
        
        // Procesar imágenes
        if (options.ProcessImages)
        {
            var imageFiles = files.Where(f => SupportedImageExtensions.Contains(f.Extension.ToLower())).ToArray();
            if (imageFiles.Length > 0)
            {
                Console.WriteLine($"Processing {imageFiles.Length} image files");
                ProcessImageFiles(imageFiles, outputPath, options);
            }
        }
    }
    
    static void ProcessVideoFiles(FileInfo[] videoFiles, string outputPath, ProcessingOptions options)
    {
        VideoSize quality = options.PreserveResolution ? VideoSize.Original : VideoSize.FullHd;
        
        foreach (var file in videoFiles)
        {
            try
            { 
                string input = file.FullName;
                string inputName = SanitizeFileName(file.Name);
                
                // Determinar automáticamente el nivel de compresión según el tamaño
                int compressionLevel = DetermineCompressionLevel(file.Length);
                options.CompressionLevel = compressionLevel;
                
                Console.WriteLine($"Auto-detected compression level: {compressionLevel} for file size: {FormatFileSize(file.Length)}");
                
                // Si es demasiado largo, recortar el nombre
                if (inputName.Length > 50)
                {
                    string extension = Path.GetExtension(inputName);
                    inputName = inputName.Substring(0, Math.Min(45, inputName.Length)) + extension;
                }
                
                // Convertir a MP4 si es necesario
                string outputExtension = ".mp4";
                if (Path.GetExtension(input).ToLower() != outputExtension)
                {
                    inputName = Path.GetFileNameWithoutExtension(inputName) + outputExtension;
                }
                
                string output = Path.Combine(outputPath, inputName);
                Console.WriteLine($"Converting video: {Path.GetFileName(input)}");
                
                ConvertVideo(input, output, quality, options.CompressionLevel);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ERROR Converting {file.Name}: {ex.Message}");
            }
        }
    }
    
    static void ProcessImageFiles(FileInfo[] imageFiles, string outputPath, ProcessingOptions options)
    {
        foreach (var file in imageFiles)
        {
            try
            {
                string input = file.FullName;
                string inputName = SanitizeFileName(file.Name);
                
                // Determinar automáticamente el nivel de compresión según el tamaño
                int compressionLevel = DetermineCompressionLevel(file.Length);
                Console.WriteLine($"Auto-detected compression level: {compressionLevel} for file size: {FormatFileSize(file.Length)}");
                
                // Si es demasiado largo, recortar el nombre
                if (inputName.Length > 50)
                {
                    string extension = Path.GetExtension(inputName);
                    inputName = inputName.Substring(0, Math.Min(45, inputName.Length)) + extension;
                }
                
                string output = Path.Combine(outputPath, inputName);
                Console.WriteLine($"Optimizing image: {Path.GetFileName(input)}");
                
                CompressImage(input, output, compressionLevel);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ERROR Optimizing {file.Name}: {ex.Message}");
            }
        }
    }
    
    // Determina automáticamente el nivel de compresión basado en el tamaño del archivo
    static int DetermineCompressionLevel(long fileSize)
    {
        // Menos de 10MB - compresión ligera
        if (fileSize < 10 * 1024 * 1024)
            return 1;
        
        // Más de 100MB - compresión fuerte
        if (fileSize > 100 * 1024 * 1024)
            return 3;
            
        // Entre 10MB y 100MB - compresión media
        return 2;
    }
    
    static string FormatFileSize(long bytes)
    {
        string[] sizes = { "B", "KB", "MB", "GB", "TB" };
        int order = 0;
        double size = bytes;
        
        while (size >= 1024 && order < sizes.Length - 1)
        {
            order++;
            size /= 1024;
        }
        
        return $"{size:0.##} {sizes[order]}";
    }
    
    static void ConvertVideo(string input, string output, VideoSize quality, int compressionLevel)
    {
        try
        {
            Console.WriteLine($"Starting conversion of {Path.GetFileName(input)}...");
            
            // Determinar el CRF (Constant Rate Factor) en base al nivel de compresión
            // Valores más bajos = mejor calidad pero archivos más grandes
            // Valores típicos: 18-23 (buena calidad), 23-28 (compresión normal), 28-30 (alta compresión)
            int crf;
            switch (compressionLevel)
            {
                case 1: // Ligera
                    crf = 20;
                    break;
                case 3: // Fuerte
                    crf = 28;
                    break;
                default: // Media
                    crf = 23;
                    break;
            }
            
            // Intentamos primero con FFmpeg directamente que permite un control más preciso
            int width = 0, height = 0;
            
            if (quality != VideoSize.Original)
            {
                width = quality == VideoSize.Hd ? 1280 : 1920;
                height = quality == VideoSize.Hd ? 720 : 1080;
            }
            
            // Corregir comillas en rutas de archivos
            string safeInput = input.Replace("\"", "\\\"");
            string safeOutput = output.Replace("\"", "\\\"");
            
            // Parámetros optimizados para reducir tamaño manteniendo calidad perceptual
            string preset = compressionLevel == 3 ? "veryslow" : "medium"; // veryslow = mejor compresión
            
            // Armar la línea de comandos
            string args = $"-i \"{safeInput}\" -c:v libx264 -crf {crf} -preset {preset} -tune film ";
            
            // Añadir filtros si es necesario redimensionar
            if (width > 0 && height > 0)
            {
                args += $"-vf scale={width}:{height} ";
            }
            
            // Optimización de audio según tamaño
            int audioBitrate = compressionLevel == 1 ? 192 : (compressionLevel == 3 ? 96 : 128);
            args += $"-c:a aac -b:a {audioBitrate}k -movflags +faststart \"{safeOutput}\"";
            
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
                
                // Si falla, intentamos con FFMpegCore como fallback
                Console.WriteLine("Trying with FFMpegCore as fallback...");
                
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
            else
            {
                Console.WriteLine($"Successfully converted {Path.GetFileName(input)}");
                
                // Verificar tamaño
                FileInfo originalFile = new FileInfo(input);
                FileInfo compressedFile = new FileInfo(output);
                
                if (compressedFile.Exists)
                {
                    double compressionRatio = (double)compressedFile.Length / originalFile.Length * 100;
                    Console.WriteLine($"Compression results: Original: {FormatFileSize(originalFile.Length)}, " +
                                      $"Compressed: {FormatFileSize(compressedFile.Length)}, " +
                                      $"Ratio: {compressionRatio:0.0}%");
                    
                    // Si el archivo comprimido es más grande, intentamos con una compresión más fuerte
                    if (compressionRatio > 95 && compressionLevel < 3)
                    {
                        Console.WriteLine("Compression not effective, retrying with higher compression level...");
                        File.Delete(output);
                        ConvertVideo(input, output, quality, compressionLevel + 1);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error during video conversion: {ex.Message}");
            throw;
        }
    }
    
    static void CompressImage(string input, string output, int compressionLevel)
    {
        try
        {
            // Usar FFmpeg para optimizar imágenes manteniendo la calidad
            string safeInput = input.Replace("\"", "\\\"");
            string safeOutput = output.Replace("\"", "\\\"");
            
            // Determinar los parámetros de compresión según la extensión y nivel
            string extension = Path.GetExtension(output).ToLower();
            string compressionArgs = "";
            
            switch (extension)
            {
                case ".jpg":
                case ".jpeg":
                    // Para JPG: Calidad 90-95 (ligera), 80-85 (media), 70-75 (fuerte)
                    int jpegQuality = compressionLevel == 1 ? 92 : (compressionLevel == 3 ? 72 : 82);
                    compressionArgs = $"-q:v {jpegQuality}";
                    break;
                case ".png":
                    // Para PNG: Nivel de compresión 0-9, donde 9 es máxima compresión sin pérdidas
                    compressionArgs = "-compression_level 9 -pred mixed";
                    break;
                default:
                    compressionArgs = "-q:v 85";
                    break;
            }
            
            string args = $"-i \"{safeInput}\" {compressionArgs} \"{safeOutput}\"";
            
            Console.WriteLine($"Running image compression: ffmpeg {args}");
            
            var process = new System.Diagnostics.Process
            {
                StartInfo = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "ffmpeg",
                    Arguments = args,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                }
            };
            
            process.Start();
            process.WaitForExit();
            
            if (process.ExitCode != 0)
            {
                throw new Exception($"Image compression failed with code {process.ExitCode}");
            }
            
            // Verificar tamaño
            FileInfo originalFile = new FileInfo(input);
            FileInfo compressedFile = new FileInfo(output);
            
            if (compressedFile.Exists)
            {
                double compressionRatio = (double)compressedFile.Length / originalFile.Length * 100;
                Console.WriteLine($"Compression results: Original: {FormatFileSize(originalFile.Length)}, " +
                                 $"Compressed: {FormatFileSize(compressedFile.Length)}, " +
                                 $"Ratio: {compressionRatio:0.0}%");
                
                // Si el archivo comprimido es más grande, intentamos con una compresión más fuerte
                if (compressionRatio > 95 && compressionLevel < 3)
                {
                    Console.WriteLine("Compression not effective, retrying with higher compression level...");
                    File.Delete(output);
                    CompressImage(input, output, compressionLevel + 1);
                }
            }
            
            Console.WriteLine($"Successfully optimized {Path.GetFileName(input)}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error compressing image {Path.GetFileName(input)}: {ex.Message}");
            
            // Fallback: simplemente copiar el archivo si falla la compresión
            try
            {
                File.Copy(input, output, true);
                Console.WriteLine($"Fallback: Copied original image to {Path.GetFileName(output)}");
            }
            catch (Exception copyEx)
            {
                Console.WriteLine($"Failed to copy original image: {copyEx.Message}");
            }
        }
    }
    
    // Sanitizar nombre de archivo eliminando caracteres inválidos y truncando si es necesario
    static string SanitizeFileName(string fileName)
    {
        // Eliminar caracteres inválidos
        string invalidChars = Regex.Escape(new string(Path.GetInvalidFileNameChars()));
        string invalidRegex = string.Format(@"[{0}]", invalidChars);
        fileName = Regex.Replace(fileName, invalidRegex, "");
        
        // Eliminar múltiples espacios
        fileName = Regex.Replace(fileName, @"\s+", " ");
        
        // Truncar si sigue siendo demasiado largo
        if (fileName.Length > 50)
        {
            fileName = fileName.Substring(0, 50);
        }
        
        return fileName.Trim();
    }
}