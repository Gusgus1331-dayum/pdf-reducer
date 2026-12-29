using System;using System.IO;using PdfReducer;
static class T{static void Main(string[] a){Directory.CreateDirectory(a[0]);var lv=(Level)Enum.Parse(typeof(Level),a[1]);
for(int i=2;i<a.Length;i++){string s;var w=System.Diagnostics.Stopwatch.StartNew();try{var r=Reducer.Run(a[i],a[0],lv,x=>{},()=>false);s=(r.Output==null?"SAME ":"OK ")+r.Before+" "+r.After+" img="+r.Images+(r.Signed?" signed":"");}catch(Exception e){s="ERR "+e.GetType().Name+" "+e.Message.Split('\n')[0]+(e is PdfBrokenException||e is PdfLockedException?"":e.StackTrace.Split('\n')[0]);}
Console.WriteLine(Path.GetFileName(a[i])+" "+s+" "+w.ElapsedMilliseconds+"ms");}}}
