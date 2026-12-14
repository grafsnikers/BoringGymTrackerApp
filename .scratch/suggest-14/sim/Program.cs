using System.Globalization;
using System.Text;
using GymTracker.Services;
using Suggest14Sim;

//dotnet run --project .scratch/suggest-14/sim -- "<запрос>" [--fixture base|dupes|orphans|ambig|empty] [--debug] [--out file]
//dotnet run --project .scratch/suggest-14/sim -- --selftest

Console.OutputEncoding = new UTF8Encoding(false);

string? query = null;
var fixture = "base";
var debug = false;
string? outPath = null;

var argv = Environment.GetCommandLineArgs();
for (var i = 1; i < argv.Length; i++)
{
    switch (argv[i])
    {
        case "--fixture":
            fixture = Require(argv, ref i, "--fixture");
            break;
        case "--debug":
            debug = true;
            break;
        case "--out":
            outPath = Require(argv, ref i, "--out");
            break;
        case "--selftest":
            var s = ExerciseNameSuggest.Score("жим", "жим лежа");
            Console.WriteLine($"ExerciseNameSuggest.Score(\"жим\", \"жим лежа\") = {s.ToString(CultureInfo.InvariantCulture)}");
            return 0;
        default:
            if (argv[i].StartsWith("--"))
            {
                Console.Error.WriteLine($"Неизвестный флаг: {argv[i]}");
                return 2;
            }

            if (query is not null)
            {
                Console.Error.WriteLine("Запрос уже задан, второй позиционный аргумент не нужен.");
                return 2;
            }

            query = argv[i];
            break;
    }
}

if (query is null)
{
    Console.Error.WriteLine("Использование: dotnet run --project .scratch/suggest-14/sim -- \"<запрос>\" [--fixture base|dupes|orphans|ambig|empty] [--debug] [--out file]");
    return 2;
}

try
{
    var report = debug
        ? Suggest14.SuggestWithDebug(query, Suggest14.Fixture(fixture))
        : Suggest14.Run(query, fixture);

    var text = string.Join(Environment.NewLine, report.Lines) + Environment.NewLine;
    Console.Write(text);

    if (outPath is not null)
    {
        File.WriteAllText(outPath, text, new UTF8Encoding(false));
        Console.WriteLine($"[written: {outPath}]");
    }

    return 0;
}
catch (ArgumentException ex)
{
    Console.Error.WriteLine(ex.Message);
    return 2;
}

static string Require(string[] argv, ref int i, string flag)
{
    if (i + 1 >= argv.Length)
    {
        throw new ArgumentException($"После {flag} нужно значение.");
    }

    return argv[++i];
}
