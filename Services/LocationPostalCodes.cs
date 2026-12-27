using NMHL.Models;
namespace NMHL.Services
{
    public static class LocationPostalCodes
    {
        public static string[] Parse(string? value) => (value ?? "")
            .Split(new[] { ',', ';', ' ', '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Trim()).Distinct().OrderBy(x => x).ToArray();
        public static string[] AllCodes(Suburb? suburb) => suburb == null ? Array.Empty<string>() :
            new[] { suburb.PostalCode }.Concat(suburb.PostalCodes
                .Select(p => p.Code)).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().OrderBy(x => x).ToArray();
        public static string Select(Suburb? suburb, string? submitted)
        {
            var codes = AllCodes(suburb);
            return codes.Contains(submitted ?? "") ? submitted! : "";
        }
    }
}
