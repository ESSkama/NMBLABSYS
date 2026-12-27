namespace NMHL.Models
{
    public enum TestRequestDetailStatus
    {
        /*This enum is used to track the status of the individual tests inside a test request. They are not the same as the Test Request status. think of the fact that 1 test request can have various test types*/

        Submitted,
        InProgress,
        Completed
    }
}
