using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json.Serialization;
namespace PegasusFDR;

internal sealed record AircraftIdentity(string Title, string? ApprovedModel,
    [property: JsonIgnore] string Key, string? IcaoType = null)
{
    internal bool Approved => ApprovedModel is not null && IcaoType is not null;
    internal static AircraftIdentity Unknown => new("Unknown aircraft", null, "");
}
// IPC metadata identifies simulation add-ons, not their licensing or authenticity.
internal static class AircraftApproval
{
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static string Clean(string? s) => (s ?? "").Split('\0')[0].Trim();
    private static bool Match(string s, string pattern) => Regex.IsMatch(s, pattern, Options);
    internal static AircraftIdentity Evaluate(string interfaceName, string? rawTitle, string? rawPath)
    {
        string title = Clean(rawTitle), path = Clean(rawPath);
        if (title.Contains('\\') || title.Contains('/')) { if(path.Length==0)path=title; title=""; }
        var parts=path.Split(new[]{'\\','/'},StringSplitOptions.RemoveEmptyEntries);
        string file=parts.LastOrDefault()??"";
        var folders=parts.Take(Math.Max(0,parts.Length-1)).ToArray();
        bool Folder(string pattern)=>folders.Any(p=>Match(p,pattern));
        // Reject explicitly identified unapproved vendors, even if another metadata field disagrees.
        bool rejected=Match(title,@"(?:^|\b)(?:flybywire|flightfactor|inibuilds|latin\s*vfr|aerosoft|laminar research|ifly)(?:\b|$)");
        var candidates=new HashSet<(string Model,string Type)>();
        void Add(bool yes,string model,string type){if(yes)candidates.Add((model,type));}
        if(!rejected && interfaceName=="XPUIPC"){
            bool toliss=Match(title,@"\btoliss\b|^toliss(?=a3)")||Folder(@"^toliss[\s_-]*a32[01](?:[\s_.-].*|neo.*|ceo.*|$)");
            bool a320=Match(title,@"a320(?!\d)")||Match(file,@"^a320(?!\d).*\.acf$");
            bool a321=Match(title,@"a321(?!\d)")||Match(file,@"^a321(?!\d).*\.acf$");
            // Variant must be explicit; a generic A321 path cannot distinguish the NEO from CEO.
            bool neo=Match(title,@"(?:a32[01][\s_-]*neo\b|\bneo\b|\ba20n\b|\ba21n\b)")||Match(file,@"^a32[01][\s_-]*neo(?:[_.-].*)?\.acf$");
            bool ceo=Match(title,@"(?:a32[01][\s_-]*ceo\b|\bceo\b)")||Match(file,@"^a32[01][\s_-]*ceo(?:[_.-].*)?\.acf$");
            Add(toliss&&a320&&!a321&&neo&&!ceo,"ToLiss A320neo","A20N");
            Add(toliss&&a320&&!a321&&ceo&&!neo,"ToLiss A320ceo","A320");
            Add(toliss&&a321&&!a320&&neo&&!ceo,"ToLiss A321neo","A21N");
            bool level=Match(title,@"\blevel[\s_-]*up\b")||Folder(@"^(?:level[\s_-]*up.*|737[\s_-]*ng[\s_-]*series(?:[\s_.-].*)?)$");
            bool zibo=Match(title,@"\bzibo\b|\bb737-800x\b")||Folder(@"^b737-800x(?:[\s_.-].*)?$");
            bool b738=Match(title,@"(?:b?737[\s_-]*800(?!\d)|\bb738\b|\b80ng\b|\bzibo[\s_-]+737(?:\s|$))")||Match(file,@"^(?:b738|737-800|80ng)(?:[_.-].*)?\.acf$");
            Add(zibo&&!level&&b738,"Zibo 737-800","B738");
            Add(level&&b738,"LevelUp 737-800","B738");
            if(Match(title,@"\b(?:fenix|pmdg|fslabs|flightsimlabs)\b"))candidates.Clear();
        }
        if(!rejected && interfaceName=="FSUIPC"){
            bool fenix=Match(title,@"\bfenix\b")||Folder(@"^(?:fnx[_-]320|fnx-aircraft-320|fenix[\s_-]+a320)(?:[\s_.-].*)?$");
            bool pmdg=Match(title,@"\bpmdg\b")||Folder(@"^pmdg-aircraft-738(?:[\s_.-].*)?$");
            bool fsl=Match(title,@"\b(?:fs[\s_-]*labs|flight[\s_-]*sim[\s_-]*labs)\b")||Folder(@"^(?:fsl|fslabs|flightsimlabs)[\s_-].*");
            bool explicitOtherAirbus=Match(title,@"a(?:319|321|330|340|350|380|220)(?!\d)");
            Add(fenix&&!explicitOtherAirbus&&!Match(title,@"a320[\s_-]*neo\b")&&(Match(title,@"a320(?!\d)")||Folder(@"^(?:fnx[_-]320|fnx-aircraft-320|fenix[\s_-]+a320)(?:[\s_.-].*)?$")),"Fenix A320","A320");
            Add(pmdg&&!Match(title,@"737[\s_-]*(?:600|700|900|max)|777|747")&&(Match(title,@"737[\s_-]*800(?!\d)|\bb738\b")||Folder(@"^pmdg-aircraft-738(?:[\s_.-].*)?$")),"PMDG 737-800","B738");
            Add(fsl&&!Match(title,@"a321[\s_-]*ceo\b")&&(Match(title,@"a321[\s_-]*neo\b|\ba21n\b")||Folder(@"^(?:fsl|fslabs|flightsimlabs)[\s_-].*(?:a321[\s_-]*neo|a21n)(?:[\s_.-].*)?$")),"FSLabs A321neo","A21N");
            if(Match(title,@"\b(?:toliss|zibo|level[\s_-]*up)\b"))candidates.Clear();
        }
        (string? Model,string? Type) chosen=candidates.Count==1?candidates.Single():(null,null);
        string key=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(interfaceName+"\0"+title.ToUpperInvariant()+"\0"+path.ToUpperInvariant())));
        string display=title.Length==0?(chosen.Model??"Unknown aircraft"):new string(title.Where(ch=>!char.IsControl(ch)).Take(100).ToArray());
        return new(display,chosen.Model,key,chosen.Type);
    }
}
