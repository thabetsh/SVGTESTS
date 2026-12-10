using System.Text.Json.Serialization;

namespace svgOnsitePerformanceTests;

internal enum Instrument { MCGS, Fluke, Lovato }

internal static class InstrumentNames
{
    public static string DisplayName(this Instrument instrument) =>
        instrument switch
        {
            Instrument.MCGS => "LCD of SVG",
            Instrument.Fluke => "Fluke 1775",
            Instrument.Lovato => "Fluke 1736",
            _ => throw new ArgumentOutOfRangeException(nameof(instrument))
        };
}

internal sealed class TestRecord
{
    public static TestRecord CreateNew() => new()
    {
        Readiness=[..Enumerable.Repeat("",7),"Ready","Ready","Ready"],
        Operations=Enumerable.Repeat("Off",10).ToArray()
    };
    public const int SvgOutputCurrent = 6;
    public static readonly string[] Stages = ["Before compensation / Source", "After compensation / Load", "After compensation / Source"];
    public static readonly string[] Parameters = ["Active power P", "Reactive power Q", "Power factor", "PF direction", "Line voltage (L-L)", "Current", "SVG output current"];
    public static readonly string[] Units = ["kW", "kVAr", "PF", "", "V", "A", "A"];
    public static readonly string[] Directions = ["Lagging", "Leading", "Unity"];
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public int Version { get; set; }
    public string Number { get; set; } = "";
    public DateTime? Date { get; set; }
    public string Location { get; set; } = "";
    public string Panel { get; set; } = "";
    public string Meter { get; set; } = "";
    public string Mode { get; set; } = "";
    public decimal? Target { get; set; }
    public string Direction { get; set; } = "";
    public decimal[] Capacities { get; set; } = [50,50,50,50,50,50,50,100,150,150];
    public string[] Readiness { get; set; } = Enumerable.Repeat("",10).ToArray();
    // Keep the original JSON key so existing ON/OFF entries remain operating states.
    [JsonPropertyName("States")]
    public string[] Operations
    {
        get;
        set => field=NormalizeOperations(value);
    } = Enumerable.Repeat("",10).ToArray();
    internal static string[] NormalizeOperations(string[] values) =>
        Enumerable.Range(0,10).Select(i=>values.ElementAtOrDefault(i) switch
        {
            "ON" or "Run" => "Run",
            "OFF" or "Off" => "Off",
            _ => ""
        }).ToArray();
    // Measurements are indexed by stage, parameter and phase. Only SVG output has a neutral.
    [JsonPropertyName("Values")] // Existing records store the MCGS readings under this key.
    public string[][][] McgsValues { get; set; } = EmptyMeasurements();
    public string[][] LcdBeforeLoad { get; set; } = Enumerable.Range(0,SvgOutputCurrent)
        .Select(_=>new[]{"","",""}).ToArray();
    public string[][][] FlukeValues { get; set; } = EmptyMeasurements();
    public string[][][] LovatoValues { get; set; } = EmptyMeasurements();
    public string[][][] Measurements(Instrument instrument) => instrument switch
    {
        Instrument.MCGS => McgsValues,
        Instrument.Fluke => FlukeValues,
        Instrument.Lovato => LovatoValues,
        _ => throw new ArgumentOutOfRangeException(nameof(instrument))
    };
    private static string[][][] EmptyMeasurements() => Enumerable.Range(0,3).Select(_ => Parameters
        .Select((_, i) => Enumerable.Repeat("", i == 6 ? 4 : 3).ToArray()).ToArray()).ToArray();
    public string Result { get; set; } = "";
    public string Remarks { get; set; } = "";
    public string Tester { get; set; } = "";
    public string Witness { get; set; } = "";
    public string TestSign { get; set; } = "";
    public string WitnessSign { get; set; } = "";

    public string RunningCapacity(int start, int count)
    {
        var indices = Enumerable.Range(start,count);
        if (indices.All(i => Operations[i] == "")) return "—";
        return indices.Where(i => Operations[i] == "Run").Sum(i => Capacities[i]).ToString("0.###");
    }
}

internal sealed record Photo(string Id, string Group, string Name, string File, string? Source = null)
{
    public static readonly string[] VideoExtensions = [".mp4",".mov",".m4v",".avi",".mkv",".wmv",".webm",".mpeg",".mpg",".3gp"];
    public bool IsVideo => VideoExtensions.Contains(Path.GetExtension(File),StringComparer.OrdinalIgnoreCase);
}
internal sealed record RecordRow(string Id, string Number, DateTime? Date, string Location, string Panel, string Result,string Configuration)
{
    internal static string Summarize(string[] operations,string[] readiness,decimal[] capacities,int start,int count,string label)
    {
        var indices=Enumerable.Range(start,count).ToArray();
        var running=indices.Where(i=>operations.ElementAtOrDefault(i)=="Run").ToArray();
        int off=indices.Count(i=>operations.ElementAtOrDefault(i)=="Off");
        int notReady=indices.Count(i=>readiness.ElementAtOrDefault(i)=="Not ready");
        string summary;
        if(running.Length>0){
            summary=$"Run {running.Length}";
            if(running.All(i=>i<capacities.Length))
                summary+=$" · {running.Sum(i=>capacities[i]):0.###} kVAr";
        }else if(off>0){
            summary=off==count?"Off":$"Off {off}/{count}";
        }else{
            int ready=indices.Count(i=>readiness.ElementAtOrDefault(i)=="Ready");
            summary=ready>0?$"Ready {ready}/{count}":"";
        }
        if(notReady>0)summary+=(summary.Length>0?" · ":"")+$"Not ready {notReady}";
        return $"{label}: {(summary.Length>0?summary:"—")}";
    }
}

