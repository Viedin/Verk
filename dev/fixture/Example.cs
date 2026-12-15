#:package Verk.Client@1.*

using Verk.Client;

var job = await Job.StartAsync();
await job.SetResultAsync(new { job.RunId });
