using System;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
class Check {
 static int Main(string[] args){
  AssemblyLoadContext.Default.Resolving+=(ctx,name)=>{
   string file=Path.Combine(args[0],name.Name+".dll");
   return File.Exists(file)?ctx.LoadFromAssemblyPath(Path.GetFullPath(file)):null;
  };
  var dll=Assembly.Load(File.ReadAllBytes(args[1]));
  var obj=Activator.CreateInstance(dll.GetType("PulseSim.FobPulseGuard",true)!);
  if(obj==null)return 1;
  Console.WriteLine("OK: ATAS-Referenzen und Konstruktor (Byte-Load). Kein Ordertest.");
  return 0;
 }
}
