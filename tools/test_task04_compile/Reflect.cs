using System;
using System.Reflection;
class Reflect {
  static void Main(string[] args) {
    string acad = @"C:\Program Files (x86)\AutoCAD 2007";
    AppDomain.CurrentDomain.AssemblyResolve += delegate(object s, ResolveEventArgs e) {
      string name = new AssemblyName(e.Name).Name + ".dll";
      string path = System.IO.Path.Combine(acad, name);
      if (System.IO.File.Exists(path)) return Assembly.LoadFrom(path);
      return null;
    };
    Assembly acdb = Assembly.LoadFrom(System.IO.Path.Combine(acad, "acdbmgd.dll"));
    Assembly acmgd = Assembly.LoadFrom(System.IO.Path.Combine(acad, "acmgd.dll"));
    foreach (string name in args) {
      Type t = acdb.GetType(name);
      if (t == null) t = acmgd.GetType(name);
      Console.WriteLine("=== " + name + " (" + (t != null) + ") ===");
      if (t == null) continue;
      string chain = "";
      Type b = t.BaseType;
      while (b != null) { chain += b.Name + " <- "; b = b.BaseType; }
      Console.WriteLine("BASE " + chain);
      foreach (PropertyInfo p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static)) {
        Console.WriteLine("PROP " + p.DeclaringType.Name + "." + p.PropertyType.Name + " " + p.Name + (p.CanRead ? " get" : "") + (p.CanWrite ? " set" : ""));
      }
      foreach (MethodInfo m in t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)) {
        if (m.IsSpecialName) continue;
        Console.WriteLine("METH " + m.ReturnType.Name + " " + m.Name + "(" + ParamList(m) + ")");
      }
    }
  }
  static string ParamList(MethodInfo m) {
    ParameterInfo[] ps = m.GetParameters();
    string[] r = new string[ps.Length];
    for (int i = 0; i < ps.Length; i++) r[i] = ps[i].ParameterType.Name + " " + ps[i].Name;
    return string.Join(", ", r);
  }
}
