using System;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Collections.Immutable;

class Program
{
    static MetadataReader R;

    static void Main(string[] args)
    {
        string path = args[0];
        string[] want = args.Skip(1).ToArray();
        using var fs = File.OpenRead(path);
        using var pe = new System.Reflection.PortableExecutable.PEReader(fs);
        R = pe.GetMetadataReader();

        foreach (var th in R.TypeDefinitions)
        {
            var td = R.GetTypeDefinition(th);
            string ns = R.GetString(td.Namespace);
            string nm = R.GetString(td.Name);
            string full = string.IsNullOrEmpty(ns) ? nm : ns + "." + nm;
            bool typeMatch = want.Any(w => !w.StartsWith("m:") && nm.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);
            var methodWants = want.Where(w => w.StartsWith("m:")).Select(w => w.Substring(2)).ToArray();
            bool methMatch = methodWants.Length > 0 && td.GetMethods().Any(mh => {
                var md0 = R.GetMethodDefinition(mh);
                string mn0 = R.GetString(md0.Name);
                return methodWants.Any(w => mn0.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);
            });
            if (!typeMatch && !methMatch) continue;

            Console.WriteLine("==== TYPE: " + full + " ====");
            Console.WriteLine("  namespace = '" + ns + "'");
            Console.WriteLine("  -- Fields --");
            foreach (var fh in td.GetFields())
            {
                var fd = R.GetFieldDefinition(fh);
                Console.WriteLine("    " + R.GetString(fd.Name));
            }
            Console.WriteLine("  -- Methods --");
            foreach (var mh in td.GetMethods())
            {
                var md = R.GetMethodDefinition(mh);
                string mn = R.GetString(md.Name);
                var pars = md.GetParameters().Select(ph => {
                    var pd = R.GetParameter(ph);
                    return "#" + pd.SequenceNumber + ":" + R.GetString(pd.Name);
                });
                Console.WriteLine("    " + mn + " (" + string.Join(", ", pars) + ")");
            }
            Console.WriteLine();
        }
    }
}
