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
        // Verificar si FFmpeg está instalado
        bool ffmpegAvailable = CheckFFmpegAvailable();
        if (!ffmpegAvailable)
        {
            Console.WriteLine("┌────────────────────────────────────────────┐");
            Console.WriteLine("│ ADVERTENCIA: FFmpeg no está disponible     │");
            Console.WriteLine("│ La compresión será limitada y más lenta    │");
            Console.WriteLine("│                                            │");
            Console.WriteLine("│ Por favor instale FFmpeg desde:            │");
            Console.WriteLine("│ https://ffmpeg.org/download.html           │");
            Console.WriteLine("└────────────────────────────────────────────┘");
            Console.WriteLine("Presione ENTER para continuar de todos modos...");
            Console.ReadLine();
        }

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
        Console.WriteLine($"\n==== Procesando carpeta: {folder.Name} ====");
        string inputPath = folder.FullName;
        string outputPath = $"{inputPath}{options.OutputDirectorySuffix}";
        
        // Evitar procesar carpetas ya comprimidas
        if (!inputPath.Contains("_NEW") && !inputPath.Contains("_Compressed"))
        {
            // Crear el directorio de salida si no existe
            Console.WriteLine($"Creando directorio de salida: {outputPath}");
            Directory.CreateDirectory(outputPath);
            
            // Procesar archivos
            Console.WriteLine("Buscando archivos para procesar...");
            ProcessFilesInFolder(folder, outputPath, options);
        }
        else
        {
            Console.WriteLine($"Omitiendo carpeta ya procesada: {folder.Name}");
        }

        // Procesar subcarpetas recursivamente
        foreach (var childFolder in folder.GetDirectories())
        {
            ProcessFolder(childFolder, options);
        }
    }
    
    static void ProcessFilesInFolder(DirectoryInfo folder, string outputPath, ProcessingOptions options)
    {
        if (!Directory.Exists(outputPath))
        {
            Console.WriteLine($"Creando directorio: {outputPath}");
            Directory.CreateDirectory(outputPath);
        }
        
        var files = folder.GetFiles();
        
        if (files.Length == 0)
        {
            Console.WriteLine($"No se encontraron archivos en: {folder.Name}");
            return;
        }
        
        Console.WriteLine($"Se encontraron {files.Length} archivos en: {folder.Name}");
        
        // Procesar videos
        if (options.ProcessVideos)
        {
            var videoFiles = files.Where(f => SupportedVideoExtensions.Contains(f.Extension.ToLower())).ToArray();
            if (videoFiles.Length > 0)
            {
                Console.WriteLine($"Procesando {videoFiles.Length} archivos de video");
                var processedCount = 0;
                foreach (var file in videoFiles)
                {
                    ProcessVideoFile(file, outputPath, options);
                    processedCount++;
                    Console.WriteLine($"Progreso: {processedCount}/{videoFiles.Length} videos");
                }
                Console.WriteLine($"Completado: {processedCount} videos procesados");
            }
            else
            {
                Console.WriteLine("No se encontraron archivos de video para procesar");
            }
        }
        
        // Procesar imágenes
        if (options.ProcessImages)
        {
            var imageFiles = files.Where(f => SupportedImageExtensions.Contains(f.Extension.ToLower())).ToArray();
            if (imageFiles.Length > 0)
            {
                Console.WriteLine($"Procesando {imageFiles.Length} imágenes");
                var processedCount = 0;
                foreach (var file in imageFiles)
                {
                    ProcessImageFile(file, outputPath, options);
                    processedCount++;
                    Console.WriteLine($"Progreso: {processedCount}/{imageFiles.Length} imágenes");
                }
                Console.WriteLine($"Completado: {processedCount} imágenes procesadas");
            }
            else
            {
                Console.WriteLine("No se encontraron imágenes para procesar");
            }
        }
        
        Console.WriteLine($"Procesamiento de carpeta completado: {folder.Name} -> {Path.GetFileName(outputPath)}");
    }
    
    static void ProcessVideoFile(FileInfo file, string outputPath, ProcessingOptions options)
    {
        try
        { 
            string input = file.FullName;
            string fileName = SanitizeFileName(file.Name);
            
            // Determinar automáticamente el nivel de compresión según el tamaño
            int compressionLevel = DetermineCompressionLevel(file.Length);
            
            Console.WriteLine($"\n>> Comprimiendo video: {Path.GetFileName(input)}");
            Console.WriteLine($"   Tamaño original: {FormatFileSize(file.Length)}");
            Console.WriteLine($"   Nivel de compresión: {compressionLevel}");
            
            // Si es demasiado largo, recortar el nombre
            if (fileName.Length > 50)
            {
                string extension = Path.GetExtension(fileName);
                fileName = fileName.Substring(0, Math.Min(45, fileName.Length)) + extension;
            }
            
            // Convertir a MP4 si es necesario
            string outputExtension = ".mp4";
            if (Path.GetExtension(input).ToLower() != outputExtension)
            {
                fileName = Path.GetFileNameWithoutExtension(fileName) + outputExtension;
            }
            
            string output = Path.Combine(outputPath, fileName);
            
            // Verificar si el directorio existe o crearlo
            string outputDir = Path.GetDirectoryName(output);
            if (!Directory.Exists(outputDir))
            {
                Directory.CreateDirectory(outputDir);
            }
            
            VideoSize quality = options.PreserveResolution ? VideoSize.Original : VideoSize.FullHd;
            
            Console.WriteLine($"   Ruta de salida: {output}");
            
            ConvertVideo(input, output, quality, compressionLevel);
            
            // Verificar si la compresión fue exitosa
            if (File.Exists(output))
            {
                FileInfo outputFile = new FileInfo(output);
                double ratioPercent = (double)outputFile.Length / file.Length * 100.0;
                
                Console.WriteLine($"   Compresión completada:");
                Console.WriteLine($"   - Tamaño original: {FormatFileSize(file.Length)}");
                Console.WriteLine($"   - Tamaño comprimido: {FormatFileSize(outputFile.Length)}");
                Console.WriteLine($"   - Ratio: {ratioPercent:F1}%");
                
                // Si el archivo comprimido es más grande, usar el original
                if (outputFile.Length >= file.Length)
                {
                    Console.WriteLine($"   ⚠ El archivo comprimido es más grande. Usando original.");
                    File.Delete(output);
                    File.Copy(input, output, true);
                }
            }
            else
            {
                Console.WriteLine($"   ⚠ Error: No se pudo generar el archivo comprimido");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"ERROR al comprimir {file.Name}: {ex.Message}");
        }
    }
    
    static void ProcessImageFile(FileInfo file, string outputPath, ProcessingOptions options)
    {
        try
        {
            string input = file.FullName;
            string fileName = SanitizeFileName(file.Name);
            
            // Determinar automáticamente el nivel de compresión según el tamaño
            int compressionLevel = DetermineCompressionLevel(file.Length);
            
            Console.WriteLine($"\n>> Optimizando imagen: {Path.GetFileName(input)}");
            Console.WriteLine($"   Tamaño original: {FormatFileSize(file.Length)}");
            
            // Si es demasiado largo, recortar el nombre
            if (fileName.Length > 50)
            {
                string extension = Path.GetExtension(fileName);
                fileName = fileName.Substring(0, Math.Min(45, fileName.Length)) + extension;
            }
            
            string output = Path.Combine(outputPath, fileName);
            
            // Verificar si el directorio existe o crearlo
            string outputDir = Path.GetDirectoryName(output);
            if (!Directory.Exists(outputDir))
            {
                Directory.CreateDirectory(outputDir);
            }
            
            CompressImage(input, output, compressionLevel);
            
            // Verificar si la compresión fue exitosa
            if (File.Exists(output))
            {
                FileInfo outputFile = new FileInfo(output);
                double ratioPercent = (double)outputFile.Length / file.Length * 100.0;
                
                Console.WriteLine($"   Compresión completada:");
                Console.WriteLine($"   - Tamaño original: {FormatFileSize(file.Length)}");
                Console.WriteLine($"   - Tamaño comprimido: {FormatFileSize(outputFile.Length)}");
                Console.WriteLine($"   - Ratio: {ratioPercent:F1}%");
            }
            else
            {
                Console.WriteLine($"   ⚠ Error: No se pudo generar el archivo comprimido");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"ERROR al optimizar {file.Name}: {ex.Message}");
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
    
    // Verificar si FFmpeg está disponible en el sistema
    static bool CheckFFmpegAvailable()
    {
        try
        {
            // Intentar ejecutar ffmpeg -version para ver si está instalado
            var process = new System.Diagnostics.Process
            {
                StartInfo = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "ffmpeg",
                    Arguments = "-version",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true
                }
            };
            
            process.Start();
            bool exited = process.WaitForExit(3000); // Esperar máximo 3 segundos
            
            if (exited && process.ExitCode == 0)
            {
                string version = process.StandardOutput.ReadToEnd();
                Console.WriteLine($"FFmpeg detectado: {version.Split('\n')[0]}");
                return true;
            }
            return false;
        }
        catch
        {
            return false;
        }
    }

    static void ConvertVideo(string input, string output, VideoSize quality, int compressionLevel)
    {
        try
        {
            // Verificar primero si el archivo existe y es accesible
            if (!File.Exists(input))
            {
                Console.WriteLine($"ERROR: El archivo de entrada no existe: {input}");
                return;
            }

            // Crear directorio de salida si no existe
            Directory.CreateDirectory(Path.GetDirectoryName(output));

            Console.WriteLine($"Starting conversion of {Path.GetFileName(input)}...");
            Console.WriteLine($"Input: {input}");
            Console.WriteLine($"Output: {output}");
            
            // Primero intentamos usar FFMpegCore (más confiable)
            try
            {
                Console.WriteLine("Usando FFMpegCore para la conversión...");
                
                // Configurar calidad según el nivel de compresión
                Speed speed = Speed.VeryFast;
                VideoSize videoSize = quality;
                AudioQuality audioQuality = AudioQuality.Normal;
                
                switch (compressionLevel)
                {
                    case 1: // Ligera - buen equilibrio
                        speed = Speed.Fast;
                        audioQuality = AudioQuality.Normal;
                        break;
                    case 3: // Fuerte
                        speed = Speed.VeryFast;
                        audioQuality = AudioQuality.Low;
                        break;
                    default: // Media
                        speed = Speed.Fast;
                        audioQuality = AudioQuality.Normal;
                        break;
                }
                
                FFMpeg.Convert(
                    input,
                    output,
                    VideoType.Mp4,
                    speed,
                    videoSize,
                    audioQuality,
                    true
                );
                
                Console.WriteLine($"Conversión completada con éxito: {Path.GetFileName(output)}");
                
                // Verificar si se redujo el tamaño
                FileInfo originalFile = new FileInfo(input);
                FileInfo compressedFile = new FileInfo(output);
                
                if (compressedFile.Exists && compressedFile.Length >= originalFile.Length)
                {
                    Console.WriteLine("El archivo comprimido es más grande que el original. Usando original...");
                    File.Delete(output);
                    File.Copy(input, output, true);
                }
                
                return;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error con FFMpegCore: {ex.Message}");
                // Continuar con el método directo
            }
            
            // Si no funciona FFMpegCore, intentamos con proceso directo
            int crf;
            string preset;
            
            switch (compressionLevel)
            {
                case 1: // Ligera
                    crf = 22;
                    preset = "fast";
                    break;
                case 3: // Fuerte
                    crf = 26;
                    preset = "veryfast";
                    break;
                default: // Media
                    crf = 23;
                    preset = "fast";
                    break;
            }
            
            int width = 0, height = 0;
            
            if (quality != VideoSize.Original)
            {
                width = quality == VideoSize.Hd ? 1280 : 1920;
                height = quality == VideoSize.Hd ? 720 : 1080;
            }
            
            string args;
            
            // Armar la línea de comandos
            if (width > 0 && height > 0)
            {
                args = $"-i \"{input}\" -c:v libx264 -crf {crf} -preset {preset} -vf scale={width}:{height} -c:a aac -b:a 128k -y \"{output}\"";
            }
            else
            {
                args = $"-i \"{input}\" -c:v libx264 -crf {crf} -preset {preset} -c:a aac -b:a 128k -y \"{output}\"";
            }
            
            Console.WriteLine($"Ejecutando: ffmpeg {args}");
            
            var process = new System.Diagnostics.Process
            {
                StartInfo = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "ffmpeg",
                    Arguments = args,
                    UseShellExecute = false,
                    CreateNoWindow = false
                }
            };
            
            process.Start();
            
            // Establecer timeout máximo (3 minutos)
            bool exited = process.WaitForExit(3 * 60 * 1000);
            
            if (!exited)
            {
                Console.WriteLine("La conversión está tardando demasiado. Terminando proceso...");
                try { process.Kill(); } catch {}
                
                // Como último recurso, usar el método .NET incorporado
                UseNetFrameworkFallback(input, output);
            }
            else if (process.ExitCode != 0)
            {
                Console.WriteLine($"Error en FFmpeg. Usando método alternativo...");
                UseNetFrameworkFallback(input, output);
            }
            else
            {
                Console.WriteLine($"Conversión completada con éxito: {Path.GetFileName(output)}");
                
                // Verificar si se redujo el tamaño
                FileInfo originalFile = new FileInfo(input);
                FileInfo compressedFile = new FileInfo(output);
                
                if (compressedFile.Exists && compressedFile.Length >= originalFile.Length)
                {
                    Console.WriteLine("El archivo comprimido es más grande que el original. Usando original...");
                    File.Delete(output);
                    File.Copy(input, output, true);
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error durante la conversión: {ex.Message}");
            
            // Último recurso: simplemente copiar el archivo
            try
            {
                File.Copy(input, output, true);
                Console.WriteLine($"Copiado archivo original: {Path.GetFileName(input)}");
            }
            catch
            {
                Console.WriteLine($"No se pudo procesar el archivo: {Path.GetFileName(input)}");
            }
        }
    }
    
    // Método alternativo que usa .NET Framework directamente
    static void UseNetFrameworkFallback(string input, string output)
    {
        try
        {
            Console.WriteLine("Usando método alternativo para copiar el archivo...");
            File.Copy(input, output, true);
            Console.WriteLine($"Archivo copiado: {Path.GetFileName(output)}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error al copiar el archivo: {ex.Message}");
        }
    }

    static void CompressImage(string input, string output, int compressionLevel)
    {
        try
        {
            // Para mayor velocidad, solo comprimimos imágenes grandes
            FileInfo inputFile = new FileInfo(input);
            
            // Si la imagen es menor de 1MB, simplemente la copiamos
            if (inputFile.Length < 1024 * 1024)
            {
                File.Copy(input, output, true);
                Console.WriteLine($"Imagen pequeña, se copia sin procesar: {Path.GetFileName(input)}");
                return;
            }
            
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
                    // Para JPG: Calidad equilibrada (1-100)
                    int jpegQuality = compressionLevel == 1 ? 92 : (compressionLevel == 3 ? 80 : 88);
                    compressionArgs = $"-q:v {jpegQuality}";
                    break;
                case ".png":
                    // Para PNG: Compresión sin pérdidas pero eficiente
                    compressionArgs = "-compression_level 9";
                    break;
                default:
                    compressionArgs = "-q:v 88";
                    break;
            }
            
            string args = $"-i \"{safeInput}\" {compressionArgs} -y \"{safeOutput}\"";
            
            Console.WriteLine($"Ejecutando compresión de imagen: ffmpeg {args}");
            
            var process = new System.Diagnostics.Process
            {
                StartInfo = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "ffmpeg",
                    Arguments = args,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };
            
            process.Start();
            
            // Establecer timeout máximo (30 segundos)
            bool exited = process.WaitForExit(30 * 1000);
            
            if (!exited || process.ExitCode != 0)
            {
                // Error o timeout, usar archivo original
                File.Copy(input, output, true);
                Console.WriteLine($"Usando imagen original: {Path.GetFileName(input)}");
                return;
            }
            
            // Verificar si se redujo el tamaño
            FileInfo compressedFile = new FileInfo(output);
            if (compressedFile.Exists && compressedFile.Length >= inputFile.Length)
            {
                Console.WriteLine("La imagen comprimida es más grande que la original. Usando original...");
                File.Delete(output);
                File.Copy(input, output, true);
                return;
            }
            
            Console.WriteLine($"Optimización exitosa: {Path.GetFileName(input)}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error comprimiendo imagen: {ex.Message}");
            
            // Fallback: simplemente copiar el archivo original
            try
            {
                File.Copy(input, output, true);
                Console.WriteLine($"Usando imagen original: {Path.GetFileName(output)}");
            }
            catch
            {
                Console.WriteLine($"No se pudo procesar el archivo: {Path.GetFileName(input)}");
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