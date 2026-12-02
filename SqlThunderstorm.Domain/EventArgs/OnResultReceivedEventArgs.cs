using SqlThunderstorm.Domain.Entities;

namespace SqlThunderstorm.Domain.EventArgs
{
    public class OnResultReceivedEventArgs
    {
        public required DataResult DataResult { get; init; }
    }
}
