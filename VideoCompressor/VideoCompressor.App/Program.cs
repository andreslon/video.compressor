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
                ProcessFilesInFolder(folder, outputPath, options);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ERROR al crear directorio de salida: {ex.Message}");
                Console.WriteLine("Intentando con ruta alternativa...");
                
                // Intentar con un nombre de carpeta sin caracteres problemáticos
                outputPath = Path.Combine(
                    Path.GetDirectoryName(inputPath),
                    $"{Path.GetFileName(inputPath).Replace(" ", "_")}_Compressed"
                );
                
                Console.WriteLine($"Ruta alternativa: {outputPath}");
                try
                {
                    Directory.CreateDirectory(outputPath);
                    ProcessFilesInFolder(folder, outputPath, options);
                }
                catch (Exception ex2)
                {
                    Console.WriteLine($"ERROR al crear directorio alternativo: {ex2.Message}");
                }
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
        
        // Lista para almacenar todos los archivos a procesar
        var filesToProcess = new ConcurrentBag<FileInfo>();
        
        // Agregar videos a la lista de procesamiento
        if (options.ProcessVideos)
        {
            var videoFiles = files.Where(f => SupportedVideoExtensions.Contains(f.Extension.ToLower())).ToArray();
            if (videoFiles.Length > 0)
            {
                Console.WriteLine($"Agregando {videoFiles.Length} archivos de video a la cola de procesamiento");
                foreach (var file in videoFiles)
                {
                    filesToProcess.Add(file);
                }
            }
            else
            {
                Console.WriteLine("No se encontraron archivos de video para procesar");
            }
        }
        
        // Agregar imágenes a la lista de procesamiento
        if (options.ProcessImages)
        {
            var imageFiles = files.Where(f => SupportedImageExtensions.Contains(f.Extension.ToLower())).ToArray();
            if (imageFiles.Length > 0)
            {
                Console.WriteLine($"Agregando {imageFiles.Length} imágenes a la cola de procesamiento");
                foreach (var file in imageFiles)
                {
                    filesToProcess.Add(file);
                }
            }
            else
            {
                Console.WriteLine("No se encontraron imágenes para procesar");
            }
        }
        
        if (filesToProcess.Count == 0)
        {
            Console.WriteLine("No hay archivos para procesar en esta carpeta");
            return;
        }
        
        Console.WriteLine($"Iniciando procesamiento paralelo de {filesToProcess.Count} archivos con 3 hilos...");
        
        // Contador para seguimiento
        int processedCount = 0;
        int totalFiles = filesToProcess.Count;
        
        // Semáforo para limitar a 3 procesos en paralelo
        SemaphoreSlim semaphore = new SemaphoreSlim(3);
        
        // Lista de tareas
        var tasks = new List<Task>();
        
        // Procesamiento paralelo
        foreach (var file in filesToProcess)
        {
            tasks.Add(Task.Run(async () => {
                try
                {
                    // Esperar a que haya un slot disponible
                    await semaphore.WaitAsync();
                    
                    Console.WriteLine($"Procesando ({Interlocked.Increment(ref processedCount)}/{totalFiles}): {file.Name}");
                    
                    bool success = false;
                    if (SupportedVideoExtensions.Contains(file.Extension.ToLower()))
                    {
                        success = ProcessVideoFile(file, outputPath, options, true);
                    }
                    else if (SupportedImageExtensions.Contains(file.Extension.ToLower()))
                    {
                        success = ProcessImageFile(file, outputPath, options, true);
                    }
                    
                    // Borrar archivo de origen si se procesó correctamente
                    if (success)
                    {
                        try
                        {
                            File.Delete(file.FullName);
                            Console.WriteLine($"  ✓ Archivo original borrado: {file.Name}");
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"  ✗ No se pudo borrar el archivo original {file.Name}: {ex.Message}");
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error procesando {file.Name}: {ex.Message}");
                }
                finally
                {
                    // Liberar un slot
                    semaphore.Release();
                }
            }));
        }
        
        // Esperar a que todas las tareas finalicen
        Task.WaitAll(tasks.ToArray());
        
        Console.WriteLine($"Procesamiento de carpeta completado: {folder.Name} -> {Path.GetFileName(outputPath)}");
        Console.WriteLine($"Se procesaron {processedCount} archivos de {totalFiles}");
    }
    
    static bool ProcessVideoFile(FileInfo file, string outputPath, ProcessingOptions options, bool keepSourceFile = false)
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
            baseName = Path.GetFileNameWithoutExtension(fileName);
            string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            fileName = $"{baseName}_{timestamp}{extension}";
            
            string output = Path.Combine(outputPath, fileName);
            
            // Si el archivo ya existe en destino y no queremos sobrescribir, omitir
            if (File.Exists(output))
            {
                FileInfo existingFile = new FileInfo(output);
                Console.WriteLine($"   ⚠ El archivo ya existe en destino ({FormatFileSize(existingFile.Length)})");
                
                // Si el archivo existente es más pequeño que el original, continuar
                if (existingFile.Length < file.Length)
                {
                    Console.WriteLine($"   ℹ El archivo existente es más pequeño, se continuará con la compresión");
                }
                else
                {
                    Console.WriteLine($"   ℹ El archivo existente es más grande o igual, omitiendo compresión");
                    return true;
                }
            }
            
            // Verificar si el directorio existe o crearlo
            string outputDir = Path.GetDirectoryName(output);
            if (!string.IsNullOrEmpty(outputDir) && !Directory.Exists(outputDir))
            {
                Directory.CreateDirectory(outputDir);
            }
            
            VideoSize quality = options.PreserveResolution ? VideoSize.Original : VideoSize.FullHd;
            
            Console.WriteLine($"   Ruta de salida: {output}");
            
            bool success = ConvertVideo(input, output, quality, compressionLevel);
            
            // Verificar si la compresión fue exitosa
            if (success && File.Exists(output))
            {
                FileInfo outputFile = new FileInfo(output);
                double ratioPercent = (double)outputFile.Length / file.Length * 100.0;
                
                Console.WriteLine($"   Compresión completada:");
                Console.WriteLine($"   - Tamaño original: {FormatFileSize(file.Length)}");
                Console.WriteLine($"   - Tamaño comprimido: {FormatFileSize(outputFile.Length)}");
                Console.WriteLine($"   - Ratio: {ratioPercent:F1}%");
                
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
    
    static bool ProcessImageFile(FileInfo file, string outputPath, ProcessingOptions options, bool keepSourceFile = false)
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
            
            Console.WriteLine($"\n>> Optimizando imagen: {Path.GetFileName(input)}");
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
            fileName = $"{baseName}_{timestamp}{extension}";
            
            string output = Path.Combine(outputPath, fileName);
            
            // Si el archivo ya existe en destino y no queremos sobrescribir, omitir
            if (File.Exists(output))
            {
                FileInfo existingFile = new FileInfo(output);
                Console.WriteLine($"   ⚠ El archivo ya existe en destino ({FormatFileSize(existingFile.Length)})");
                
                // Si el archivo existente es más pequeño que el original, continuar
                if (existingFile.Length < file.Length)
                {
                    Console.WriteLine($"   ℹ El archivo existente es más pequeño, se continuará con la compresión");
                }
                else
                {
                    Console.WriteLine($"   ℹ El archivo existente es más grande o igual, omitiendo compresión");
                    return true;
                }
            }
            
            // Verificar si el directorio existe o crearlo
            string outputDir = Path.GetDirectoryName(output);
            if (!string.IsNullOrEmpty(outputDir) && !Directory.Exists(outputDir))
            {
                Directory.CreateDirectory(outputDir);
            }
            
            bool success = CompressImage(input, output, compressionLevel);
            
            // Verificar si la compresión fue exitosa
            if (success && File.Exists(output))
            {
                FileInfo outputFile = new FileInfo(output);
                double ratioPercent = (double)outputFile.Length / file.Length * 100.0;
                
                Console.WriteLine($"   Compresión completada:");
                Console.WriteLine($"   - Tamaño original: {FormatFileSize(file.Length)}");
                Console.WriteLine($"   - Tamaño comprimido: {FormatFileSize(outputFile.Length)}");
                Console.WriteLine($"   - Ratio: {ratioPercent:F1}%");
                Console.WriteLine($"   - Archivo: {Path.GetFileName(output)}");
                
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

    static bool ConvertVideo(string input, string output, VideoSize quality, int compressionLevel)
    {
        try
        {
            // Verificar primero si el archivo existe y es accesible
            if (!File.Exists(input))
            {
                Console.WriteLine($"ERROR: El archivo de entrada no existe: {input}");
                return false;
            }
            
            // Sanitizar rutas para evitar problemas con caracteres especiales
            input = SanitizePath(input);
            
            // Para evitar problemas con caracteres especiales en la ruta de salida
            string outputDir = Path.GetDirectoryName(output);
            string outputFileName = Path.GetFileName(output);
            
            // Sanitizar el nombre del archivo de salida para evitar caracteres problemáticos
            outputFileName = SanitizeFileName(outputFileName);
            
            // Reconstruir la ruta de salida correctamente sanitizada
            output = Path.Combine(SanitizePath(outputDir), outputFileName);
            
            // Crear directorio de salida si no existe
            if (!string.IsNullOrEmpty(outputDir) && !Directory.Exists(outputDir))
            {
                Directory.CreateDirectory(outputDir);
            }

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
                    Console.WriteLine("El archivo comprimido es más grande que el original, intentando comprimir más...");
                    // Intentar comprimir con parámetros más fuertes
                    return FallbackConvertVideo(input, output, quality, 3);
                }
                
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error con FFMpegCore: {ex.Message}");
                // Continuar con el método directo mediante FFmpeg
            }
            
            return FallbackConvertVideo(input, output, quality, compressionLevel);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error durante la conversión: {ex.Message}");
            return false;
        }
    }

    // Método alternativo para conversión mediante línea de comandos
    static bool FallbackConvertVideo(string input, string output, VideoSize quality, int compressionLevel)
    {
        try {
            Console.WriteLine("Usando FFmpeg directo para la conversión...");
            
            // Crear un archivo temporal en el directorio temporal del sistema
            string tempDir = Path.GetTempPath();
            string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string tempFileName = $"temp_{timestamp}_{DateTime.Now.Ticks}_{new Random().Next(1000, 9999)}.mp4";
            string tempOutput = Path.Combine(tempDir, tempFileName);
            
            Console.WriteLine($"Usando archivo temporal: {tempOutput}");
            
            // Definir parámetros de compresión basados en el nivel
            int crf;
            string preset;
            
            switch (compressionLevel)
            {
                case 1: // Ligera
                    crf = 22;
                    preset = "fast";
                    break;
                case 3: // Fuerte
                    crf = 28;
                    preset = "veryfast";
                    break;
                default: // Media
                    crf = 24;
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
            
            // Armar la línea de comandos usando la ruta temporal
            if (width > 0 && height > 0)
            {
                args = $"-i \"{input}\" -c:v libx264 -crf {crf} -preset {preset} -vf scale={width}:{height} -c:a aac -b:a 128k -y \"{tempOutput}\"";
            }
            else
            {
                args = $"-i \"{input}\" -c:v libx264 -crf {crf} -preset {preset} -c:a aac -b:a 128k -y \"{tempOutput}\"";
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
            
            // Establecer timeout máximo (5 minutos)
            bool exited = process.WaitForExit(5 * 60 * 1000);
            
            if (!exited)
            {
                Console.WriteLine("La conversión está tardando demasiado. Terminando proceso...");
                try { process.Kill(); } catch {}
                return false;
            }
            else if (process.ExitCode != 0)
            {
                Console.WriteLine($"Error en FFmpeg. Intentando con configuración más simple...");
                
                // Usar configuración ultrafast con nombre de archivo más simple
                string simpleName = $"simple_{timestamp}_{DateTime.Now.Ticks}.mp4";
                string simpleOutput = Path.Combine(tempDir, simpleName);
                
                args = $"-i \"{input}\" -c:v libx264 -preset ultrafast -crf 28 -c:a aac -b:a 128k -y \"{simpleOutput}\"";
                
                var retryProcess = new System.Diagnostics.Process
                {
                    StartInfo = new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = "ffmpeg",
                        Arguments = args,
                        UseShellExecute = false,
                        CreateNoWindow = false
                    }
                };
                
                Console.WriteLine($"Reintentando con: ffmpeg {args}");
                retryProcess.Start();
                exited = retryProcess.WaitForExit(3 * 60 * 1000);
                
                if (!exited || retryProcess.ExitCode != 0)
                {
                    Console.WriteLine("Falló la compresión simplificada. No se pudo comprimir.");
                    return false;
                }
                
                // Si llegamos aquí, usar el archivo simple como resultado
                tempOutput = simpleOutput;
            }
            
            // Si llegamos aquí, la compresión fue exitosa
            if (File.Exists(tempOutput))
            {
                // Verificar tamaño
                FileInfo originalFile = new FileInfo(input);
                FileInfo compressedFile = new FileInfo(tempOutput);
                
                Console.WriteLine($"Archivo original: {FormatFileSize(originalFile.Length)}");
                Console.WriteLine($"Archivo comprimido: {FormatFileSize(compressedFile.Length)}");
                
                // Crear la carpeta de destino si no existe
                string outputDir = Path.GetDirectoryName(output);
                if (!string.IsNullOrEmpty(outputDir) && !Directory.Exists(outputDir))
                {
                    Directory.CreateDirectory(outputDir);
                }
                
                try 
                {
                    // Copiar el archivo temporal a la ubicación final con el nombre original
                    if (File.Exists(output))
                        File.Delete(output);
                        
                    File.Copy(tempOutput, output, true);
                    File.Delete(tempOutput); // Eliminar el archivo temporal
                    
                    Console.WriteLine($"✓ Archivo comprimido correctamente: {Path.GetFileName(output)}");
                    double compressionRatio = (double)compressedFile.Length / originalFile.Length * 100;
                    Console.WriteLine($"Ratio de compresión: {compressionRatio:F1}% del original");
                    
                    return true;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error al finalizar la compresión: {ex.Message}");
                    
                    // Intento final para grabar el archivo en algún lugar
                    try 
                    {
                        string fallbackOutput = Path.Combine(
                            outputDir,
                            $"emergency_copy_{Path.GetFileNameWithoutExtension(output)}_{timestamp}_{DateTime.Now.Ticks}.mp4"
                        );
                        
                        File.Copy(tempOutput, fallbackOutput, true);
                        File.Delete(tempOutput);
                        
                        Console.WriteLine($"⚠ Se creó una copia alternativa: {Path.GetFileName(fallbackOutput)}");
                        return true;
                    }
                    catch 
                    {
                        Console.WriteLine("⚠ No se pudo crear ninguna copia. La compresión falló completamente.");
                        return false;
                    }
                }
            }
            
            return false;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error en la conversión: {ex.Message}");
            return false;
        }
    }

    static bool CompressImage(string input, string output, int compressionLevel)
    {
        try
        {
            // Para mayor velocidad, solo comprimimos imágenes grandes
            FileInfo inputFile = new FileInfo(input);
            
            // Carpeta temporal del sistema
            string tempDir = Path.GetTempPath();
            string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string tempFileName = $"temp_img_{timestamp}_{DateTime.Now.Ticks}_{new Random().Next(1000, 9999)}{Path.GetExtension(input)}";
            string tempOutput = Path.Combine(tempDir, tempFileName);
            
            // Si la imagen es menor de 1MB, simplemente copiar
            if (inputFile.Length < 1024 * 1024)
            {
                Console.WriteLine($"Imagen pequeña, copiando sin compresión: {Path.GetFileName(input)}");
                
                // Asegurar que exista la carpeta de destino
                string outputDir = Path.GetDirectoryName(output);
                if (!string.IsNullOrEmpty(outputDir) && !Directory.Exists(outputDir))
                {
                    Directory.CreateDirectory(outputDir);
                }
                
                // Copiar directamente al destino final con el nombre original
                if (File.Exists(output))
                    File.Delete(output);
                    
                File.Copy(input, output, true);
                
                Console.WriteLine($"✓ Imagen copiada con su nombre original: {Path.GetFileName(output)}");
                return true;
            }
            
            // Para imágenes más grandes, comprimir usando una ubicación temporal
            string compressionArgs = "";
            string extension = Path.GetExtension(input).ToLower();
            
            switch (extension)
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
            
            string args = $"-i \"{input}\" {compressionArgs} -y \"{tempOutput}\"";
            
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
            bool exited = process.WaitForExit(30 * 1000);
            
            if (!exited || process.ExitCode != 0)
            {
                Console.WriteLine("Fallo en compresión de imagen, usando imagen original...");
                
                // Asegurar que exista la carpeta de destino
                string outputDir = Path.GetDirectoryName(output);
                if (!string.IsNullOrEmpty(outputDir) && !Directory.Exists(outputDir))
                {
                    Directory.CreateDirectory(outputDir);
                }
                
                // Copiar directamente
                if (File.Exists(output))
                    File.Delete(output);
                    
                File.Copy(input, output, true);
                
                Console.WriteLine($"✓ Imagen copiada sin compresión: {Path.GetFileName(output)}");
                return true;
            }
            
            // Verificar tamaño
            FileInfo compressedFile = new FileInfo(tempOutput);
            if (compressedFile.Exists && compressedFile.Length >= inputFile.Length)
            {
                Console.WriteLine("La imagen comprimida es más grande que la original, usando original...");
                
                if (File.Exists(tempOutput))
                    File.Delete(tempOutput);
                
                // Asegurar que exista la carpeta de destino
                string outputDir = Path.GetDirectoryName(output);
                if (!string.IsNullOrEmpty(outputDir) && !Directory.Exists(outputDir))
                {
                    Directory.CreateDirectory(outputDir);
                }
                
                // Copiar directamente
                if (File.Exists(output))
                    File.Delete(output);
                
                File.Copy(input, output, true);
                
                Console.WriteLine($"✓ Imagen copiada sin compresión: {Path.GetFileName(output)}");
                return true;
            }
            
            // Copiar al destino final con nombre original
            try
            {
                // Asegurar que exista la carpeta de destino
                string outputDir = Path.GetDirectoryName(output);
                if (!string.IsNullOrEmpty(outputDir) && !Directory.Exists(outputDir))
                {
                    Directory.CreateDirectory(outputDir);
                }
                
                if (File.Exists(output))
                    File.Delete(output);
                
                // Copiar al destino final
                File.Copy(tempOutput, output, true);
                File.Delete(tempOutput);
                
                Console.WriteLine($"✓ Imagen optimizada correctamente: {Path.GetFileName(output)}");
                double compressionRatio = (double)compressedFile.Length / inputFile.Length * 100;
                Console.WriteLine($"Ratio de compresión: {compressionRatio:F1}% del original");
                
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error copiando la imagen comprimida: {ex.Message}");
                return false;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error comprimiendo imagen: {ex.Message}");
            return false;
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