namespace Pipeline.Dossiers;

/// <summary>
/// Phase 5 placeholder. Outlet dossiers live in <c>sources/&lt;outlet&gt;.yaml</c>,
/// validated against a domain model where every fact carries an evidence URL (a history
/// entry with an empty evidence list fails validation and cannot render). No code yet —
/// this marker keeps the module's folder and namespace in place.
/// </summary>
internal static class DossiersModule
{
    /// <summary>Fixed dossier section order (PLAN Phase 5), for reference only.</summary>
    public const string SectionOrder =
        "founding -> ownership -> funding -> editorial-leadership -> documented-events -> right-of-reply";
}
