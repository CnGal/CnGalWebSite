using CnGalWebSite.DrawingBed.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace CnGalWebSite.DrawingBed.Services
{
    /// <summary>
    /// 零依赖 ffmpeg + ffprobe 进程封装，替代停更的 xFFmpeg.NET：
    /// 使用 ArgumentList 防注入、剥离嵌入视频轨与元数据、支持超时/取消与整棵进程树终止，并清理未完成的输出文件。
    /// </summary>
    public sealed class FfmpegAudioTranscoder : IAudioTranscoder
    {
        private static readonly TimeSpan DefaultTranscodeTimeout = TimeSpan.FromSeconds(120);
        private static readonly TimeSpan DefaultProbeTimeout = TimeSpan.FromSeconds(15);

        private readonly FFmpegOptions _options;
        private readonly ILogger<FfmpegAudioTranscoder> _logger;

        public FfmpegAudioTranscoder(IOptions<FFmpegOptions> options, ILogger<FfmpegAudioTranscoder> logger)
        {
            _options = options.Value;
            _logger = logger;
        }

        public async Task<TimeSpan> TranscodeToMp3Async(string inputPath, string outputPath, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(inputPath) || !File.Exists(inputPath))
            {
                throw new FileNotFoundException($"裁剪音频失败，文件不存在：{inputPath}", inputPath);
            }

            var ffmpegPath = ResolveFfmpegPath(_options.Path);
            var ffprobePath = ResolveFfprobePath(ffmpegPath);

            try
            {
                var transcodeArgs = BuildTranscodeArguments(inputPath, outputPath);
                var (exitCode, _, stderr) = await RunProcessAsync(ffmpegPath, transcodeArgs, DefaultTranscodeTimeout, cancellationToken)
                    .ConfigureAwait(false);

                if (exitCode != 0 || !File.Exists(outputPath))
                {
                    throw new InvalidOperationException($"ffmpeg 音频转码失败，退出码：{exitCode}，输出：{stderr}");
                }
            }
            catch
            {
                TryDeleteFile(outputPath);
                throw;
            }

            try
            {
                var probeArgs = BuildProbeDurationArguments(outputPath);
                var (probeExitCode, stdout, probeStderr) = await RunProcessAsync(ffprobePath, probeArgs, DefaultProbeTimeout, cancellationToken)
                    .ConfigureAwait(false);

                if (probeExitCode == 0 && TryParseDurationSeconds(stdout, out var duration))
                {
                    return duration;
                }

                _logger.LogWarning("ffprobe 读取音频时长失败：{Path}，退出码：{ExitCode}，输出：{Stderr}", outputPath, probeExitCode, probeStderr);
                return TimeSpan.Zero;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                TryDeleteFile(outputPath);
                throw;
            }
            catch (Exception ex)
            {
                // 时长读取失败不影响上传，避免因探针异常导致合法音频被拒绝
                _logger.LogWarning(ex, "读取音频时长失败：{Path}", outputPath);
                return TimeSpan.Zero;
            }
        }

        internal static string ResolveFfmpegPath(string configuredPath, bool? isLinuxOverride = null)
        {
            if (!string.IsNullOrWhiteSpace(configuredPath))
            {
                return configuredPath.Trim();
            }

            var isLinux = isLinuxOverride ?? RuntimeInformation.IsOSPlatform(OSPlatform.Linux);
            if (isLinux && File.Exists("/usr/bin/ffmpeg"))
            {
                return "/usr/bin/ffmpeg";
            }

            return "ffmpeg";
        }

        internal static string ResolveFfprobePath(string ffmpegPath)
        {
            if (string.IsNullOrWhiteSpace(ffmpegPath))
            {
                return "ffprobe";
            }

            var isPosixStyle = ffmpegPath.Contains('/') && !ffmpegPath.Contains('\\');
            var fileName = Path.GetFileName(ffmpegPath);
            var isExe = fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
            var probeName = isExe ? "ffprobe.exe" : "ffprobe";
            var directory = Path.GetDirectoryName(ffmpegPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                return isPosixStyle
                    ? $"{directory.Replace('\\', '/').TrimEnd('/')}/{probeName}"
                    : Path.Combine(directory, probeName);
            }

            return probeName;
        }

        internal static IReadOnlyList<string> BuildTranscodeArguments(string inputPath, string outputPath) =>
        [
            "-nostdin",
            "-y",
            "-i", inputPath,
            "-vn",
            "-map_metadata", "-1",
            "-codec:a", "libmp3lame",
            "-qscale:a", "5",
            outputPath
        ];

        internal static IReadOnlyList<string> BuildProbeDurationArguments(string outputPath) =>
        [
            "-v", "error",
            "-show_entries", "format=duration",
            "-of", "default=noprint_wrappers=1:nokey=1",
            outputPath
        ];

        internal static bool TryParseDurationSeconds(string stdout, out TimeSpan duration)
        {
            duration = TimeSpan.Zero;
            if (string.IsNullOrWhiteSpace(stdout))
            {
                return false;
            }

            foreach (var rawLine in stdout.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                if (double.TryParse(rawLine.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)
                    && double.IsFinite(seconds)
                    && seconds > 0)
                {
                    duration = TimeSpan.FromSeconds(seconds);
                    return true;
                }
            }

            return false;
        }

        private static async Task<(int ExitCode, string StdOut, string StdErr)> RunProcessAsync(
            string executable,
            IReadOnlyList<string> arguments,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(timeout);

            var startInfo = new ProcessStartInfo
            {
                FileName = executable,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            foreach (var arg in arguments)
            {
                startInfo.ArgumentList.Add(arg);
            }

            using var process = new Process { StartInfo = startInfo };
            if (!process.Start())
            {
                throw new InvalidOperationException($"无法启动外部进程：{executable}");
            }

            // 并发排空 stdout/stderr，避免大元数据或日志写满管道缓冲区引发死锁
            var stdOutTask = process.StandardOutput.ReadToEndAsync(timeoutCts.Token);
            var stdErrTask = process.StandardError.ReadToEndAsync(timeoutCts.Token);

            try
            {
                await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
                var stdOut = await stdOutTask.ConfigureAwait(false);
                var stdErr = await stdErrTask.ConfigureAwait(false);
                return (process.ExitCode, stdOut, stdErr);
            }
            catch (OperationCanceledException)
            {
                TryKillProcessTree(process);
                if (!cancellationToken.IsCancellationRequested)
                {
                    throw new TimeoutException($"外部进程执行超时（{timeout.TotalSeconds:0}s）：{executable}");
                }

                throw;
            }
            catch
            {
                TryKillProcessTree(process);
                throw;
            }
        }

        private static void TryKillProcessTree(Process process)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch
            {
                // 进程可能已退出，忽略终止异常
            }
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
                // 忽略清理失败
            }
        }
    }
}
