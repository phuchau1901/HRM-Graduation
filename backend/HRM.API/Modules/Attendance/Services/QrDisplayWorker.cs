using System.Collections.Concurrent;
using HRM.API.Modules.Attendance.DTOs;
using Microsoft.Extensions.Options;
namespace HRM.API.Modules.Attendance.Services;
public sealed class QrDisplayOptions {
 public bool WorkerEnabled {get;set;}=true;
 public int PollSeconds {get;set;}=5;
 public int LifetimeSeconds {get;set;}=60;
}
// The token cache is process-local; the database keeps only hashes.
// Different replicas may issue independent valid sessions, never revoke one another's QR.
public sealed class QrDisplayState {
 internal sealed class Slot { internal readonly SemaphoreSlim Gate=new(1,1);internal QrCreated? Current; }
 private readonly ConcurrentDictionary<(string,int),Slot> slots=new();
 internal Slot Get(string location,int seconds)=>slots.GetOrAdd((location,seconds),_=>new());
}
public sealed class QrDisplayWorker(IServiceScopeFactory scopes,IOptions<QrDisplayOptions> options,TimeProvider clock,ILogger<QrDisplayWorker> logger):BackgroundService {
 protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
  using var context=HRM.API.Logging.TerminalLogContext.BeginJob("Attendance");
  if(!options.Value.WorkerEnabled)return;
  while(!stoppingToken.IsCancellationRequested) {
   try {await using var scope=scopes.CreateAsyncScope();await scope.ServiceProvider.GetRequiredService<AttendanceOperationsService>().RotateDisplayQr(stoppingToken);}
   catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){break;}
   catch(Exception error){logger.LogWarning("QR rotation failed {ErrorType}",error.GetBaseException().GetType().FullName);}
   try{await Task.Delay(TimeSpan.FromSeconds(options.Value.PollSeconds),clock,stoppingToken);}
   catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){break;}
  }
 }
}
