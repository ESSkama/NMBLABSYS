namespace NMHL.Models
{
    public enum TestRequestStatus
    {
        Submitted,                  //Dr submitted Test Request
        SamplesReceived,           //Lab Tech received samples
        InProgress,               //Lab Tech is working on atleast 1 test request
        Completed,               // *ALL* tests on the rerquest have been completed and results are available
        ReleasedbyDoctor,       //Dr has viewed and released results to patient
        Cancelled              //Dr/Lab Tech has cancelled the request
    }
}
