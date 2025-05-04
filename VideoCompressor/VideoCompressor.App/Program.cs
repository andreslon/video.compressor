using FFMpegCore;
using FFMpegCore.Enums;
using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Threading;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;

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
        
        // Limpiar la ruta de salida de espacios en blanco al final
        string outputPath = $"{inputPath.TrimEnd()}{options.OutputDirectorySuffix}";
        
        Console.WriteLine($"Ruta de entrada: {inputPath}");
        Console.WriteLine($"Ruta de salida: {outputPath}");
        
        // Evitar procesar carpetas ya comprimidas
        if (!inputPath.Contains("_NEW") && !inputPath.Contains("_Compressed"))
        {
            // Crear el directorio de salida si no existe
            try 
            {
                Console.WriteLine($"Creando directorio de salida: {outputPath}");
                Directory.CreateDirectory(outputPath);
                
                // Procesar archivos
                Console.WriteLine("Buscando archivos para procesar...");
                
                // Obtener todos los archivos que se pueden procesar
                var files = folder.GetFiles();
                var videosToProcess = files.Where(f => SupportedVideoExtensions.Contains(f.Extension.ToLower())).ToList();
                var imagesToProcess = files.Where(f => SupportedImageExtensions.Contains(f.Extension.ToLower())).ToList();
                
                int totalFiles = 0;
                if (options.ProcessVideos)
                {
                    Console.WriteLine($"Se encontraron {videosToProcess.Count} archivos de video");
                    totalFiles += videosToProcess.Count;
                }
                
                if (options.ProcessImages)
                {
                    Console.WriteLine($"Se encontraron {imagesToProcess.Count} imágenes");
                    totalFiles += imagesToProcess.Count;
                }
                
                if (totalFiles == 0)
                {
                    Console.WriteLine("No hay archivos para procesar en esta carpeta");
                }
                else
                {
                    Console.WriteLine($"Procesando {totalFiles} archivos...");
                    int processedCount = 0;
                    
                    // Procesar videos
                    if (options.ProcessVideos)
                    {
                        foreach (var videoFile in videosToProcess)
                        {
                            processedCount++;
                            Console.WriteLine($"Procesando video ({processedCount}/{totalFiles}): {videoFile.Name}");
                            bool success = ProcessVideo(videoFile, outputPath, options);
                            
                            if (success)
                            {
                                try
                                {
                                    // Eliminar archivo original
                                    Console.WriteLine($"Eliminando archivo original: {videoFile.Name}");
                                    File.Delete(videoFile.FullName);
                                    Console.WriteLine($"✓ ARCHIVO ORIGINAL ELIMINADO: {videoFile.Name}");
                                }
                                catch (Exception ex)
                                {
                                    Console.WriteLine($"✗ ERROR AL ELIMINAR ARCHIVO ORIGINAL: {ex.Message}");
                                }
                            }
                        }
                    }
                    
                    // Procesar imágenes
                    if (options.ProcessImages)
                    {
                        foreach (var imageFile in imagesToProcess)
                        {
                            processedCount++;
                            Console.WriteLine($"Procesando imagen ({processedCount}/{totalFiles}): {imageFile.Name}");
                            bool success = ProcessImage(imageFile, outputPath, options);
                            
                            if (success)
                            {
                                try
                                {
                                    // Eliminar archivo original
                                    Console.WriteLine($"Eliminando archivo original: {imageFile.Name}");
                                    File.Delete(imageFile.FullName);
                                    Console.WriteLine($"✓ ARCHIVO ORIGINAL ELIMINADO: {imageFile.Name}");
                                }
                                catch (Exception ex)
                                {
                                    Console.WriteLine($"✗ ERROR AL ELIMINAR ARCHIVO ORIGINAL: {ex.Message}");
                                }
                            }
                        }
                    }
                    
                    Console.WriteLine($"Procesamiento completado. {processedCount} archivos procesados.");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ERROR al procesar carpeta: {ex.Message}");
            }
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
    
    static bool ProcessVideo(FileInfo file, string outputPath, ProcessingOptions options)
    {
        try
        { 
            string input = file.FullName;
            string fileName = SanitizeFileName(file.Name);
            
            // Determinar automáticamente el nivel de compresión según el tamaño
            int compressionLevel = DetermineCompressionLevel(file.Length);
            
            Console.WriteLine($">> Comprimiendo video: {Path.GetFileName(input)}");
            Console.WriteLine($"   Tamaño original: {FormatFileSize(file.Length)}");
            Console.WriteLine($"   Nivel de compresión: {compressionLevel}");
            
            // Si es demasiado largo, recortar el nombre pero mantener extensión
            string extension = Path.GetExtension(fileName);
            string baseName = Path.GetFileNameWithoutExtension(fileName);
            
            if (fileName.Length > 50)
            {
                fileName = baseName.Substring(0, Math.Min(45, baseName.Length)) + extension;
            }
            
            // Convertir a MP4 solo si no es ya un MP4
            string outputExtension = Path.GetExtension(fileName).ToLower();
            if (outputExtension != ".mp4" && (outputExtension == ".mov" || outputExtension == ".avi" || outputExtension == ".mkv" || outputExtension == ".wmv"))
            {
                fileName = baseName + ".mp4";
                extension = ".mp4";
                Console.WriteLine($"   Convertido a formato MP4: {fileName}");
            }
            else if (string.IsNullOrEmpty(outputExtension)) 
            {
                // Si no tiene extensión, añadir .mp4
                fileName = fileName + ".mp4";
                extension = ".mp4";
                Console.WriteLine($"   Añadida extensión .mp4: {fileName}");
            }
            
            // Añadir timestamp al nombre para evitar duplicados
            string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            fileName = $"{timestamp}_{baseName}{extension}";
            
            string output = Path.Combine(outputPath, fileName);
            
            // Si el archivo ya existe en destino, omitir
            if (File.Exists(output))
            {
                FileInfo existingFile = new FileInfo(output);
                Console.WriteLine($"   ⚠ El archivo ya existe en destino ({FormatFileSize(existingFile.Length)})");
                return false;
            }
            
            // Verificar si el directorio existe o crearlo
            string outputDir = Path.GetDirectoryName(output);
            if (!string.IsNullOrEmpty(outputDir) && !Directory.Exists(outputDir))
            {
                Directory.CreateDirectory(outputDir);
            }
            
            // Calidad de video
            VideoSize quality = options.PreserveResolution ? VideoSize.Original : VideoSize.FullHd;
            
            Console.WriteLine($"   Ruta de salida: {output}");
            
            // Intentar comprimir el video
            bool success = false;
            
            try
            {
                // Configurar calidad según el nivel de compresión
                Speed speed = Speed.VeryFast;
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
                    quality,
                    audioQuality,
                    true
                );
                
                success = true;
                Console.WriteLine($"   Conversión completada con éxito");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"   Error con FFMpegCore: {ex.Message}");
                
                // Intentar con FFmpeg directo
                try
                {
                    int crf = (compressionLevel == 1) ? 22 : ((compressionLevel == 3) ? 28 : 24);
                    string preset = (compressionLevel == 3) ? "veryfast" : "fast";
                    
                    var process = new System.Diagnostics.Process
                    {
                        StartInfo = new System.Diagnostics.ProcessStartInfo
                        {
                            FileName = "ffmpeg",
                            Arguments = $"-i \"{input}\" -c:v libx264 -crf {crf} -preset {preset} -c:a aac -b:a 128k -y \"{output}\"",
                            UseShellExecute = false,
                            CreateNoWindow = false
                        }
                    };
                    
                    process.Start();
                    bool exited = process.WaitForExit(5 * 60 * 1000); // 5 minutos
                    
                    success = exited && process.ExitCode == 0 && File.Exists(output);
                    
                    if (success)
                    {
                        Console.WriteLine($"   Conversión completada usando FFmpeg directo");
                    }
                    else
                    {
                        Console.WriteLine($"   Error en la conversión usando FFmpeg directo");
                    }
                }
                catch (Exception ffmpegEx)
                {
                    Console.WriteLine($"   Error ejecutando FFmpeg: {ffmpegEx.Message}");
                }
            }
            
            // Verificar si la compresión fue exitosa
            if (success && File.Exists(output))
            {
                FileInfo outputFile = new FileInfo(output);
                double ratioPercent = (double)outputFile.Length / file.Length * 100.0;
                
                Console.WriteLine($"   Compresión completada:");
                Console.WriteLine($"   - Tamaño original: {FormatFileSize(file.Length)}");
                Console.WriteLine($"   - Tamaño comprimido: {FormatFileSize(outputFile.Length)}");
                Console.WriteLine($"   - Ratio: {ratioPercent:F1}%");
                Console.WriteLine($"   - ORIGINAL SERÁ ELIMINADO");
                
                // Si el archivo comprimido es más grande, usar el original
                if (outputFile.Length >= file.Length)
                {
                    Console.WriteLine($"   ⚠ El archivo comprimido es más grande que el original, usando original");
                    File.Delete(output);
                    File.Copy(input, output);
                }
                
                return true;
            }
            else
            {
                Console.WriteLine($"   ⚠ Error: No se pudo generar el archivo comprimido");
                return false;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"ERROR al comprimir {file.Name}: {ex.Message}");
            return false;
        }
    }
    
    static bool ProcessImage(FileInfo file, string outputPath, ProcessingOptions options)
    {
        try
        {
            string input = file.FullName;
            string fileName = SanitizeFileName(file.Name);
            
            // Asegurarse de que el nombre tiene una extensión
            string extension = Path.GetExtension(fileName);
            if (string.IsNullOrEmpty(extension))
            {
                // Si no tiene extensión, obtenerla del archivo original o usar .jpg
                extension = Path.GetExtension(file.Name);
                if (string.IsNullOrEmpty(extension))
                    extension = ".jpg";
                
                fileName = fileName + extension;
                Console.WriteLine($"Extensión agregada: {extension}");
            }
            
            // Determinar automáticamente el nivel de compresión según el tamaño
            int compressionLevel = DetermineCompressionLevel(file.Length);
            
            Console.WriteLine($">> Optimizando imagen: {Path.GetFileName(input)}");
            Console.WriteLine($"   Tamaño original: {FormatFileSize(file.Length)}");
            
            // Si es demasiado largo, recortar el nombre pero mantener extensión
            string baseName = Path.GetFileNameWithoutExtension(fileName);
            if (fileName.Length > 50)
            {
                fileName = baseName.Substring(0, Math.Min(45, baseName.Length)) + extension;
                baseName = Path.GetFileNameWithoutExtension(fileName);
            }
            
            // Añadir timestamp al nombre para evitar duplicados
            string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            fileName = $"{timestamp}_{baseName}{extension}";
            
            string output = Path.Combine(outputPath, fileName);
            
            // Si el archivo ya existe en destino, omitir
            if (File.Exists(output))
            {
                FileInfo existingFile = new FileInfo(output);
                Console.WriteLine($"   ⚠ El archivo ya existe en destino ({FormatFileSize(existingFile.Length)})");
                return false;
            }
            
            // Verificar si el directorio existe o crearlo
            string outputDir = Path.GetDirectoryName(output);
            if (!string.IsNullOrEmpty(outputDir) && !Directory.Exists(outputDir))
            {
                Directory.CreateDirectory(outputDir);
            }
            
            // Si la imagen es menor de 1MB, simplemente copiar
            if (file.Length < 1024 * 1024)
            {
                Console.WriteLine($"   Imagen pequeña, copiando sin compresión: {Path.GetFileName(input)}");
                File.Copy(input, output, true);
                Console.WriteLine($"   ✓ Imagen copiada: {Path.GetFileName(output)}");
                return true;
            }
            
            // Para imágenes más grandes, comprimir usando FFmpeg
            bool success = false;
            
            try
            {
                // Comprimir según el tipo de archivo
                string compressionArgs = "";
                string extension_lower = extension.ToLower();
                
                switch (extension_lower)
                {
                    case ".jpg":
                    case ".jpeg":
                        int jpegQuality = compressionLevel == 1 ? 90 : (compressionLevel == 3 ? 75 : 85);
                        compressionArgs = $"-q:v {jpegQuality}";
                        break;
                    case ".png":
                        compressionArgs = "-compression_level 9";
                        break;
                    default:
                        compressionArgs = "-q:v 85";
                        break;
                }
                
                var process = new System.Diagnostics.Process
                {
                    StartInfo = new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = "ffmpeg",
                        Arguments = $"-i \"{input}\" {compressionArgs} -y \"{output}\"",
                        UseShellExecute = false,
                        CreateNoWindow = true
                    }
                };
                
                process.Start();
                bool exited = process.WaitForExit(30 * 1000); // 30 segundos max
                
                success = exited && process.ExitCode == 0 && File.Exists(output);
                
                if (!success)
                {
                    Console.WriteLine($"   Error en la compresión de imagen, copiando original");
                    File.Copy(input, output, true);
                    success = true;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"   Error en la compresión: {ex.Message}, copiando original");
                File.Copy(input, output, true);
                success = true;
            }
            
            // Verificar si la operación fue exitosa
            if (success && File.Exists(output))
            {
                FileInfo outputFile = new FileInfo(output);
                double ratioPercent = (double)outputFile.Length / file.Length * 100.0;
                
                Console.WriteLine($"   Operación completada:");
                Console.WriteLine($"   - Tamaño original: {FormatFileSize(file.Length)}");
                Console.WriteLine($"   - Tamaño nuevo: {FormatFileSize(outputFile.Length)}");
                Console.WriteLine($"   - Ratio: {ratioPercent:F1}%");
                Console.WriteLine($"   - ORIGINAL SERÁ ELIMINADO");
                
                // Si el archivo comprimido es más grande, usar el original
                if (outputFile.Length >= file.Length)
                {
                    Console.WriteLine($"   ⚠ El archivo comprimido es más grande que el original, usando original");
                    File.Delete(output);
                    File.Copy(input, output);
                }
                
                return true;
            }
            else
            {
                Console.WriteLine($"   ⚠ Error: No se pudo generar el archivo comprimido");
                return false;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"ERROR al optimizar {file.Name}: {ex.Message}");
            return false;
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
    
    // Sanitizar nombre de archivo eliminando caracteres inválidos y truncando si es necesario
    static string SanitizeFileName(string fileName)
    {
        // Separar extensión y nombre base
        string extension = Path.GetExtension(fileName);
        string baseName = Path.GetFileNameWithoutExtension(fileName);
        
        // Eliminar caracteres inválidos
        string invalidChars = Regex.Escape(new string(Path.GetInvalidFileNameChars()));
        string invalidRegex = string.Format(@"[{0}]", invalidChars);
        baseName = Regex.Replace(baseName, invalidRegex, "");
        
        // Eliminar múltiples espacios
        baseName = Regex.Replace(baseName, @"\s+", " ");
        
        // Truncar si sigue siendo demasiado largo, pero preservar extensión
        if (baseName.Length > 50)
        {
            baseName = baseName.Substring(0, 50);
        }
        
        // Reconstruir nombre con extensión
        return (baseName.Trim() + extension);
    }

    static string SanitizePath(string path)
    {
        // Eliminar espacios al principio y final
        path = path.Trim();
        
        // Reemplazar múltiples espacios consecutivos con uno solo
        path = Regex.Replace(path, @"\s+", " ");
        
        // Asegurarse de que la ruta no termine en \ o / (excepto si es una raíz como C:\)
        if (path.Length > 3 && (path.EndsWith("\\") || path.EndsWith("/")))
        {
            path = path.TrimEnd('\\', '/');
        }
        
        return path;
    }
}