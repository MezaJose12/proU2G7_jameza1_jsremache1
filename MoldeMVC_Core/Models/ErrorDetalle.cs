namespace MoldeMVC_Core.Models
{
    public class ErrorDetalle
    {
        public string? RequestId { get; set; }

        public bool ShowRequestId => !string.IsNullOrEmpty(RequestId);
    }
}
