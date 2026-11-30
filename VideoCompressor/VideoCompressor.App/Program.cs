using System.Diagnostics;
using System.Text.RegularExpressions;
using FFMpegCore;
using ImageMagick;

// Definición de clase para las opciones de procesamiento
class ProcessingOptions
{
    public bool ProcessVideos { get; set; } = true;
    public bool ProcessImages { get; set; } = true;
    public bool PreserveResolution { get; set; } = true;
    public string OutputDirectorySuffix { get; set; } = "_Compressed";
    // Imágenes por debajo de este tamaño se copian sin recomprimir (evita pérdida de calidad sin ganancia real)
    public long MinImageSizeToCompress { get; set; } = 100 * 1024;
    // Mantener metadatos EXIF (fecha, cámara, GPS) en las imágenes
    public bool KeepImageMetadata { get; set; } = true;
}

// Resultado de un intento de optimización
enum OptimizationOutcome
{
    Compressed,     // Se generó un archivo más pequeño
    KeptOriginal,   // El optimizado no era más pequeño: se conservó una copia del original
    Failed          // No se pudo generar salida válida: el original NO se elimina
}

class Program
{
    // Formatos de video soportados (se convierten a MP4 H.264/AAC)
    static readonly HashSet<string> SupportedVideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".m4v", ".mov", ".qt", ".avi", ".mkv", ".wmv", ".asf", ".flv", ".f4v",
        ".webm", ".ogv", ".mpg", ".mpeg", ".mpe", ".m2v", ".ts", ".mts", ".m2ts",
        ".vob", ".3gp", ".3g2", ".rm", ".rmvb", ".divx", ".mxf", ".dv"
    };

    // Formatos de imagen soportados (procesados con Magick.NET)
    static readonly HashSet<string> SupportedImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".jpe", ".jfif", ".png", ".webp", ".gif", ".bmp", ".dib",
        ".tif", ".tiff", ".heic", ".heif", ".avif", ".jxl"
    };

    static bool _ffmpegAvailable;

    static void Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;

        _ffmpegAvailable = ConfigureFFmpeg();
        if (!_ffmpegAvailable)
        {
            Console.WriteLine("┌────────────────────────────────────────────┐");
            Console.WriteLine("│ ADVERTENCIA: FFmpeg no está disponible     │");
            Console.WriteLine("│ Los videos NO serán procesados.            │");
            Console.WriteLine("│ Las imágenes sí se procesarán.             │");
            Console.WriteLine("│                                            │");
            Console.WriteLine("│ Por favor instale FFmpeg desde:            │");
            Console.WriteLine("│ https://ffmpeg.org/download.html           │");
            Console.WriteLine("└────────────────────────────────────────────┘");
        }

        var options = new ProcessingOptions();

        // Permitir pasar la carpeta como argumento: VideoCompressor.App "D:\Fotos"
        if (args.Length > 0)
        {
            RunFolder(SanitizePath(args[0]), options);
            return;
        }

        while (true)
        {
            string inputFolderPath;
            do
            {
                Console.Write("Input Folder Path: ");
                inputFolderPath = SanitizePath(Console.ReadLine() ?? string.Empty);
            } while (string.IsNullOrEmpty(inputFolderPath));

            RunFolder(inputFolderPath, options);
        }
    }

    static void RunFolder(string path, ProcessingOptions options)
    {
        var dir = new DirectoryInfo(path);
        if (!dir.Exists)
        {
            Console.WriteLine($"✗ La carpeta no existe: {path}");
            return;
        }

        Console.WriteLine("Starting Compression...");
        var stats = new Stats();
        ProcessFolder(dir, options, stats);
        Console.WriteLine();
        Console.WriteLine("==== Resumen ====");
        Console.WriteLine($"Archivos comprimidos:      {stats.Compressed}");
        Console.WriteLine($"Sin ganancia (original):   {stats.KeptOriginal}");
        Console.WriteLine($"Fallidos (no eliminados):  {stats.Failed}");
        Console.WriteLine($"Tamaño original total:     {FormatFileSize(stats.OriginalBytes)}");
        Console.WriteLine($"Tamaño final total:        {FormatFileSize(stats.FinalBytes)}");
        Console.WriteLine($"Espacio ahorrado:          {FormatFileSize(stats.OriginalBytes - stats.FinalBytes)}");
        Console.WriteLine("Finished Compression...");
    }

    class Stats
    {
        public int Compressed, KeptOriginal, Failed;
        public long OriginalBytes, FinalBytes;
    }

    static void ProcessFolder(DirectoryInfo folder, ProcessingOptions options, Stats stats)
    {
        Console.WriteLine($"\n==== Procesando carpeta: {folder.Name} ====");
        string inputPath = folder.FullName;

        // Limpiar la ruta de salida de espacios en blanco al final
        string outputPath = $"{inputPath.TrimEnd()}{options.OutputDirectorySuffix}";

        // Evitar procesar carpetas ya comprimidas
        if (inputPath.Contains("_NEW") || inputPath.Contains(options.OutputDirectorySuffix))
        {
            Console.WriteLine($"Omitiendo carpeta ya procesada: {folder.Name}");
            return;
        }

        // Tomar la lista de subcarpetas antes de crear la carpeta de salida
        DirectoryInfo[] childFolders;
        try
        {
            childFolders = folder.GetDirectories();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"ERROR al listar subcarpetas: {ex.Message}");
            childFolders = [];
        }

        try
        {
            var files = folder.GetFiles();
            var videosToProcess = options.ProcessVideos && _ffmpegAvailable
                ? files.Where(f => SupportedVideoExtensions.Contains(f.Extension)).ToList()
                : [];
            var imagesToProcess = options.ProcessImages
                ? files.Where(f => SupportedImageExtensions.Contains(f.Extension)).ToList()
                : [];

            if (options.ProcessVideos && !_ffmpegAvailable)
            {
                int skipped = files.Count(f => SupportedVideoExtensions.Contains(f.Extension));
                if (skipped > 0)
                    Console.WriteLine($"⚠ {skipped} videos omitidos (FFmpeg no disponible)");
            }

            Console.WriteLine($"Ruta de entrada: {inputPath}");
            Console.WriteLine($"Ruta de salida: {outputPath}");
            Console.WriteLine($"Se encontraron {videosToProcess.Count} archivos de video");
            Console.WriteLine($"Se encontraron {imagesToProcess.Count} imágenes");

            int totalFiles = videosToProcess.Count + imagesToProcess.Count;
            if (totalFiles == 0)
            {
                Console.WriteLine("No hay archivos para procesar en esta carpeta");
            }
            else
            {
                Directory.CreateDirectory(outputPath);
                int processedCount = 0;

                foreach (var videoFile in videosToProcess)
                {
                    processedCount++;
                    Console.WriteLine($"Procesando video ({processedCount}/{totalFiles}): {videoFile.Name}");
                    var result = ProcessVideo(videoFile, outputPath, options);
                    HandleResult(videoFile, result, stats);
                }

                foreach (var imageFile in imagesToProcess)
                {
                    processedCount++;
                    Console.WriteLine($"Procesando imagen ({processedCount}/{totalFiles}): {imageFile.Name}");
                    var result = ProcessImage(imageFile, outputPath, options);
                    HandleResult(imageFile, result, stats);
                }

                Console.WriteLine($"Procesamiento completado. {processedCount} archivos procesados.");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"ERROR al procesar carpeta: {ex.Message}");
        }

        // Procesar subcarpetas recursivamente
        foreach (var childFolder in childFolders)
        {
            ProcessFolder(childFolder, options, stats);
        }
    }

    // Elimina el original solo si existe una salida válida que no pesa más que el original
    static void HandleResult(FileInfo original, (OptimizationOutcome Outcome, string? FinalPath) result, Stats stats)
    {
        long originalSize = original.Length;

        if (result.Outcome == OptimizationOutcome.Failed || result.FinalPath == null)
        {
            stats.Failed++;
            Console.WriteLine($"   ✗ Original conservado (no se elimina): {original.Name}");
            return;
        }

        var finalFile = new FileInfo(result.FinalPath);
        if (!finalFile.Exists || finalFile.Length == 0 || finalFile.Length > originalSize)
        {
            stats.Failed++;
            Console.WriteLine($"   ✗ Validación final falló, original conservado: {original.Name}");
            return;
        }

        try
        {
            File.Delete(original.FullName);
            Console.WriteLine($"   ✓ ARCHIVO ORIGINAL ELIMINADO: {original.Name}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"   ✗ ERROR AL ELIMINAR ARCHIVO ORIGINAL: {ex.Message}");
        }

        if (result.Outcome == OptimizationOutcome.Compressed) stats.Compressed++;
        else stats.KeptOriginal++;
        stats.OriginalBytes += originalSize;
        stats.FinalBytes += finalFile.Length;
    }

    static (OptimizationOutcome, string?) ProcessVideo(FileInfo file, string outputPath, ProcessingOptions options)
    {
        string tempOutput = string.Empty;
        try
        {
            int compressionLevel = DetermineCompressionLevel(file.Length);
            string baseName = BuildOutputBaseName(file.Name);

            Console.WriteLine($">> Comprimiendo video: {file.Name}");
            Console.WriteLine($"   Tamaño original: {FormatFileSize(file.Length)}");
            Console.WriteLine($"   Nivel de compresión: {compressionLevel}");

            // Se escribe a un archivo temporal y solo se renombra si pasa la validación de tamaño
            tempOutput = Path.Combine(outputPath, $"{baseName}.partial.mp4");

            int crf = compressionLevel switch { 1 => 23, 3 => 28, _ => 26 };
            string preset = compressionLevel == 3 ? "veryfast" : "medium";
            string audioBitrate = compressionLevel == 3 ? "96k" : "128k";
            // yuv420p exige dimensiones pares; opcionalmente limitar a 1920 px
            string scale = options.PreserveResolution
                ? "scale=trunc(iw/2)*2:trunc(ih/2)*2"
                : "scale=w='min(1920,iw)':h='min(1920,ih)':force_original_aspect_ratio=decrease:force_divisible_by=2";

            string ffArgs =
                "-map 0:v:0 -map 0:a? -sn -dn -map_metadata 0 " +
                $"-c:v libx264 -preset {preset} -crf {crf} -pix_fmt yuv420p -vf \"{scale}\" " +
                $"-c:a aac -b:a {audioBitrate} -movflags +faststart";

            var sw = Stopwatch.StartNew();
            var ffResult = FFMpegArguments
                .FromFileInput(file.FullName)
                .OutputToFile(tempOutput, true, o => o.WithCustomArgument(ffArgs))
                .ProcessSynchronously(throwOnError: false);
            sw.Stop();

            bool ok = ffResult.Success;
            if (!ok)
            {
                string lastError = ffResult.StandardError.LastOrDefault(l => !string.IsNullOrWhiteSpace(l)) ?? "";
                Console.WriteLine($"   ⚠ FFmpeg reportó un error (código {ffResult.ExitCode}): {lastError}");
                TryDelete(tempOutput);
            }
            else
                Console.WriteLine($"   Conversión completada en {sw.Elapsed:hh\\:mm\\:ss}");

            // Video ilegible o error de FFmpeg: no tocar el original
            if (!ok)
                return (OptimizationOutcome.Failed, null);

            return FinalizeOutput(file, tempOutput, outputPath, baseName, ".mp4");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"ERROR al comprimir {file.Name}: {ex.Message}");
            TryDelete(tempOutput);
            return (OptimizationOutcome.Failed, null);
        }
    }

    static (OptimizationOutcome, string?) ProcessImage(FileInfo file, string outputPath, ProcessingOptions options)
    {
        string tempOutput = string.Empty;
        try
        {
            int compressionLevel = DetermineCompressionLevel(file.Length);
            string baseName = BuildOutputBaseName(file.Name);

            Console.WriteLine($">> Optimizando imagen: {file.Name}");
            Console.WriteLine($"   Tamaño original: {FormatFileSize(file.Length)}");

            // Imágenes muy pequeñas: copiar sin recomprimir
            if (file.Length < options.MinImageSizeToCompress)
            {
                Console.WriteLine("   Imagen pequeña, copiando sin compresión");
                return FinalizeOutput(file, null, outputPath, baseName, file.Extension);
            }

            var (format, outExt) = GetImageOutputFormat(file.Extension);
            if (format == MagickFormat.Unknown)
            {
                Console.WriteLine("   Formato sin codificador disponible, se conserva el original");
                return FinalizeOutput(file, null, outputPath, baseName, file.Extension);
            }

            tempOutput = Path.Combine(outputPath, $"{baseName}.partial{outExt}");

            try
            {
                EncodeImage(file.FullName, tempOutput, format, compressionLevel, options);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"   ⚠ No se pudo recomprimir ({ex.Message}), se conservará el original");
                TryDelete(tempOutput);
                return FinalizeOutput(file, null, outputPath, baseName, file.Extension);
            }

            return FinalizeOutput(file, tempOutput, outputPath, baseName, outExt);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"ERROR al optimizar {file.Name}: {ex.Message}");
            TryDelete(tempOutput);
            return (OptimizationOutcome.Failed, null);
        }
    }

    // Formato de salida por extensión (Unknown = solo copiar). BMP (sin compresión) se convierte a PNG sin pérdida.
    static (MagickFormat Format, string Extension) GetImageOutputFormat(string extension)
    {
        string ext = extension.ToLowerInvariant();
        return ext switch
        {
            ".jpg" or ".jpeg" or ".jpe" or ".jfif" => (MagickFormat.Jpeg, ext),
            ".png" => (MagickFormat.Png, ext),
            ".webp" => (MagickFormat.WebP, ext),
            ".gif" => (MagickFormat.Gif, ext),
            ".tif" or ".tiff" => (MagickFormat.Tiff, ext),
            // HEIC/HEIF: Magick.NET puede leerlos pero no tiene codificador; se conservan tal cual
            ".heic" or ".heif" => (MagickFormat.Unknown, ext),
            ".avif" => (MagickFormat.Avif, ext),
            ".jxl" => (MagickFormat.Jxl, ext),
            ".bmp" or ".dib" => (MagickFormat.Png, ".png"),
            _ => throw new NotSupportedException($"Formato no soportado: {extension}")
        };
    }

    static void EncodeImage(string input, string output, MagickFormat format, int compressionLevel, ProcessingOptions options)
    {
        uint quality = compressionLevel switch { 1 => 85, 3 => 75, _ => 80 };

        using var images = new MagickImageCollection(input);
        bool animated = images.Count > 1;

        if (animated)
        {
            // GIF/WebP animado: optimizar los frames sin recodificar con pérdida
            images.Coalesce();
            foreach (var img in images)
                ApplyEncoderSettings(img, format, quality, options);
            if (format == MagickFormat.Gif)
                images.OptimizeTransparency();
            images.Write(output, format);
            return;
        }

        var image = images[0];
        // Aplicar la orientación EXIF a los píxeles (evita fotos giradas)
        image.AutoOrient();
        ApplyEncoderSettings(image, format, quality, options);
        image.Write(output, format);
    }

    static void ApplyEncoderSettings(IMagickImage<byte> image, MagickFormat format, uint quality, ProcessingOptions options)
    {
        if (!options.KeepImageMetadata)
            image.Strip();
        else
            image.RemoveProfile("8bim"); // Miniaturas/datos de Photoshop: peso sin valor

        switch (format)
        {
            case MagickFormat.Jpeg:
                image.Quality = quality;
                image.Settings.Interlace = Interlace.Jpeg; // JPEG progresivo, suele ser más pequeño
                image.Settings.SetDefine(MagickFormat.Jpeg, "sampling-factor", "4:2:0");
                break;
            case MagickFormat.Png:
                // Sin pérdida: máxima compresión zlib con filtrado adaptativo
                image.Settings.SetDefine(MagickFormat.Png, "compression-level", "9");
                image.Settings.SetDefine(MagickFormat.Png, "compression-filter", "5");
                image.Settings.SetDefine(MagickFormat.Png, "compression-strategy", "1");
                break;
            case MagickFormat.WebP:
                image.Quality = quality;
                image.Settings.SetDefine(MagickFormat.WebP, "method", "6");
                break;
            case MagickFormat.Tiff:
                image.Settings.Compression = CompressionMethod.Zip; // Sin pérdida
                break;
            case MagickFormat.Avif:
            case MagickFormat.Jxl:
                image.Quality = quality;
                break;
        }
    }

    // Validación central: el archivo optimizado NUNCA puede pesar más que el original.
    // Si no es más pequeño (o no existe), se descarta y se copia el original tal cual.
    static (OptimizationOutcome, string?) FinalizeOutput(FileInfo original, string? candidatePath, string outputDir, string baseName, string candidateExtension)
    {
        long originalSize = original.Length;

        if (candidatePath != null && File.Exists(candidatePath))
        {
            long candidateSize = new FileInfo(candidatePath).Length;
            if (candidateSize > 0 && candidateSize < originalSize)
            {
                string finalPath = GetUniquePath(outputDir, baseName, candidateExtension);
                File.Move(candidatePath, finalPath);
                double ratioPercent = (double)candidateSize / originalSize * 100.0;
                Console.WriteLine("   Compresión completada:");
                Console.WriteLine($"   - Tamaño original: {FormatFileSize(originalSize)}");
                Console.WriteLine($"   - Tamaño comprimido: {FormatFileSize(candidateSize)}");
                Console.WriteLine($"   - Ratio: {ratioPercent:F1}%");
                return (OptimizationOutcome.Compressed, finalPath);
            }

            Console.WriteLine($"   ⚠ Optimizado ({FormatFileSize(candidateSize)}) no es menor que el original ({FormatFileSize(originalSize)}), se usa el original");
            TryDelete(candidatePath);
        }

        // Conservar el original con su propia extensión (nunca un .avi renombrado a .mp4)
        try
        {
            string finalPath = GetUniquePath(outputDir, baseName, original.Extension);
            File.Copy(original.FullName, finalPath, overwrite: false);
            if (new FileInfo(finalPath).Length != originalSize)
            {
                TryDelete(finalPath);
                Console.WriteLine("   ✗ La copia del original no coincide en tamaño");
                return (OptimizationOutcome.Failed, null);
            }
            Console.WriteLine($"   Original copiado: {Path.GetFileName(finalPath)}");
            return (OptimizationOutcome.KeptOriginal, finalPath);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"   ✗ Error copiando original: {ex.Message}");
            return (OptimizationOutcome.Failed, null);
        }
    }

    // Nombre base de salida: timestamp + nombre saneado y truncado
    static string BuildOutputBaseName(string originalName)
    {
        string baseName = Path.GetFileNameWithoutExtension(SanitizeFileName(originalName));
        if (baseName.Length > 45)
            baseName = baseName[..45].Trim();
        if (string.IsNullOrEmpty(baseName))
            baseName = "file";
        string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        return $"{timestamp}_{baseName}";
    }

    static string GetUniquePath(string dir, string baseName, string extension)
    {
        string path = Path.Combine(dir, baseName + extension);
        int i = 1;
        while (File.Exists(path))
            path = Path.Combine(dir, $"{baseName}_{i++}{extension}");
        return path;
    }

    static void TryDelete(string? path)
    {
        if (string.IsNullOrEmpty(path)) return;
        try { if (File.Exists(path)) File.Delete(path); } catch { /* ignorar */ }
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
        double size = Math.Abs((double)bytes);

        while (size >= 1024 && order < sizes.Length - 1)
        {
            order++;
            size /= 1024;
        }

        return $"{(bytes < 0 ? "-" : "")}{size:0.##} {sizes[order]}";
    }

    // Busca ffmpeg junto al ejecutable o en el PATH y configura FFMpegCore
    static bool ConfigureFFmpeg()
    {
        string exeName = OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg";
        string appDir = AppContext.BaseDirectory;
        string binaryFolder = File.Exists(Path.Combine(appDir, exeName)) ? appDir : string.Empty;

        GlobalFFOptions.Configure(new FFOptions
        {
            BinaryFolder = binaryFolder,
            TemporaryFilesFolder = Path.GetTempPath()
        });

        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = string.IsNullOrEmpty(binaryFolder) ? "ffmpeg" : Path.Combine(binaryFolder, exeName),
                    Arguments = "-version",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true
                }
            };

            process.Start();
            string version = process.StandardOutput.ReadToEnd();
            bool exited = process.WaitForExit(5000);

            if (exited && process.ExitCode == 0)
            {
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
        // Eliminar espacios y comillas (al arrastrar una carpeta a la consola se agregan comillas)
        path = path.Trim().Trim('"').Trim();

        // Asegurarse de que la ruta no termine en \ o / (excepto si es una raíz como C:\)
        if (path.Length > 3 && (path.EndsWith("\\") || path.EndsWith("/")))
        {
            path = path.TrimEnd('\\', '/');
        }

        return path;
    }
}
