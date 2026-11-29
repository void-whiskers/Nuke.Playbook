using System;
using System.Collections.Generic;

namespace Nuke.Playbook.BuildTest.Data.SqlServer.Context.Models;

public partial class AccessPolicy
{
    public int Id { get; set; }

    public bool Active { get; set; }

    public bool Manage { get; set; }

    public bool Listen { get; set; }

    public bool Send { get; set; }

    public string? Email { get; set; }

    public int? AddedBy { get; set; }

    public DateTime AddedDate { get; set; }

    public int? UpdatedBy { get; set; }

    public DateTime UpdatedDate { get; set; }

    public string? PrimaryKey { get; set; }

    public string? SecondaryKey { get; set; }

    public string? Name { get; set; }

    public string? Tag { get; set; }

    public long? ExpiryInMinutes { get; set; }
}
