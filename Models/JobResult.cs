using System.Collections.Generic;

namespace LatestFileCopyApp.Models
{
    public class JobResult
    {
        public JobResult(string jobName) => JobName = jobName;

        public string JobName { get; }
        public int ZipsCreated { get; set; }
        public int ZipsPublished { get; set; }
        public int FilesZipped { get; set; }
        public int FilesFailed { get; set; }
        public List<string> Errors { get; } = new();

        public bool Success => Errors.Count == 0 && FilesFailed == 0;

        public static JobResult Failed(string jobName, string error)
        {
            var r = new JobResult(jobName);
            r.Errors.Add(error);
            return r;
        }
    }
}
