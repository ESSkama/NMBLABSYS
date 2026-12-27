using NMHL.Models;
using System.ComponentModel.DataAnnotations;

public class SampleType
{
    public int SampleTypeId { get; set; }
    [MaxLength(50)]
    public string SampleTypeName { get; set; }
    public bool IsActive { get; set; } = true;  // ✅ ADD THIS LINE
    public ICollection<Sample> Samples { get; set; }
    public ICollection<TestType> TestTypes { get; set; }
}