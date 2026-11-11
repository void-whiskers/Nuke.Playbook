using System;
using System.Collections.Generic;

namespace Nuke.Playbook.BuildTest.Data.SqlServer.Context.Models;

public partial class ActionLog
{
    public int Id { get; set; }

    public string Action { get; set; } = null!;

    public string Email { get; set; } = null!;

    public decimal? Duration { get; set; }

    public int? Records { get; set; }

    public bool CacheHit { get; set; }

    public int? CacheHits { get; set; }

    public string? Text { get; set; }

    public int? AddedBy { get; set; }

    public DateTime AddedDate { get; set; }

    public int? UpdatedBy { get; set; }

    public DateTime UpdatedDate { get; set; }
}
