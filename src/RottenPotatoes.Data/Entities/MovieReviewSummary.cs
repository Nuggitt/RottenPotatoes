using System;
using System.Collections.Generic;

namespace RottenPotatoes.Data.Entities;

public partial class MovieReviewSummary
{
    public uint MovieId { get; set; }

    public string Summary { get; set; } = null!;

    public string Praise { get; set; } = null!;

    public string Criticism { get; set; } = null!;

    public uint ReviewCount { get; set; }

    public string Model { get; set; } = null!;

    public DateTime GeneratedAt { get; set; }

    public virtual Movie Movie { get; set; } = null!;
}
