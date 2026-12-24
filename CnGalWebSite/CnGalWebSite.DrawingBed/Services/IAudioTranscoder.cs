using System;
using System.Threading;
using System.Threading.Tasks;

namespace CnGalWebSite.DrawingBed.Services
{
    public interface IAudioTranscoder
    {
        Task<TimeSpan> TranscodeToMp3Async(string inputPath, string outputPath, CancellationToken cancellationToken = default);
    }
}
