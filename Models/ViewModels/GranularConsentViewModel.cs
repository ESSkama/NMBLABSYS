using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using NMHL.Models;
namespace NMHL.Models.ViewModels;
public class GranularGrantViewModel
{
    [Range(1, int.MaxValue)] public int DoctorId { get; set; }
    [MinLength(1, ErrorMessage = "Select at least one released test.")]
    public List<int> SelectedDetailIds { get; set; } = new();
    [ValidateNever] public List<Doctor> Doctors { get; set; } = new();
    [ValidateNever] public List<TestRequestDetail> Tests { get; set; } = new();
}
