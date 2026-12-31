# Starts Unity on a test project and watches it and the whole PC. Soft stop first, kill only that process if memory still runs short.
param([Parameter(Mandatory)][string]$unity,[Parameter(Mandatory)][string]$proj,[string]$api='d3d12')
Remove-Item "$proj\stop.txt","$proj\cover.txt","$proj\mem.txt","$proj\covered.txt" -ErrorAction SilentlyContinue
$limit=New-Object Diagnostics.PerformanceCounter 'Memory','Commit Limit'; $used=New-Object Diagnostics.PerformanceCounter 'Memory','Committed Bytes'
"commit free before: {0:0.0} GB" -f (($limit.NextValue()-$used.NextValue())/1GB)
$u = Start-Process $unity -ArgumentList '-projectPath',"`"$proj`"",'-logFile',"`"$proj\editor.log`"","-force-$api",'-job-worker-count','4' -PassThru
"started $($u.Id)"; $t0=Get-Date; $why='exited by itself'; $lines=[Collections.Generic.List[string]]::new()
while(-not $u.HasExited){
  $u.Refresh(); $m=$u.PrivateMemorySize64/1GB; $c=$used.NextValue()/1GB; $free=$limit.NextValue()/1GB-$c
  if(Test-Path "$proj\cover.txt"){ $lines.Add(("{0:HH:mm:ss.f} editor {1:0.00} pc {2:0.00} free {3:0.0}" -f (Get-Date),$m,$c,$free)) }
  if($free -lt 3.5 -and (Test-Path "$proj\covered.txt") -and -not (Test-Path "$proj\stop.txt")){ 'stop' | Set-Content "$proj\stop.txt" }
  if($free -lt 1.8){ $why="killed: only $([math]::Round($free,1)) GB left on the PC"; $u.Kill(); break }
  if(((Get-Date)-$t0).TotalSeconds -gt 540){ $why='killed: timeout'; $u.Kill(); break }
  Start-Sleep -Milliseconds 150 }
"$why after {0:0} s" -f ((Get-Date)-$t0).TotalSeconds
if(Test-Path "$proj\cover.txt"){ '--- editor'; Get-Content "$proj\cover.txt"; '--- memory in GB'; for($i=0;$i -lt $lines.Count;$i+=5){ $lines[$i] }; $lines | Set-Content "$proj\mem.txt" }
