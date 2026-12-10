namespace MindCare.Api.Services;

/// <summary>Sekcija šablona beleški (jedna ćelija u notebook-u).</summary>
public record NoteSection(string Key, string Title, string Hint);

/// <summary>Šablon (tip) beleški za sesiju uživo.</summary>
public record NoteTemplate(string Code, string Name, string Description, NoteSection[] Sections);

/// <summary>
/// Široko prihvaćeni formati kliničkih beleški (SOAP, DAP, BIRP, GIRP, PIE) + prvi intervju i slobodne beleške.
/// Jedini izvor istine - frontend ih učitava preko GET /api/therapist/note-templates.
/// </summary>
public static class NoteTemplates
{
    /// <summary>Oznaka "tipa beleški" za AI chat sesije iz mobilne aplikacije (koristi se u filterima).</summary>
    public const string AiCheckIn = "AI_CHECKIN";

    public static readonly NoteTemplate[] All =
    {
        new("SOAP", "SOAP", "Subjective, Objective, Assessment, Plan", new NoteSection[]
        {
            new("S", "S - Subjective", "What the patient reports: complaints, feelings, quotes."),
            new("O", "O - Objective", "Therapist observations: behavior, affect, appearance, test results."),
            new("A", "A - Assessment", "Clinical assessment and interpretation, progress toward goals."),
            new("P", "P - Plan", "Next steps, homework, next session appointment."),
        }),
        new("DAP", "DAP", "Data, Assessment, Plan", new NoteSection[]
        {
            new("D", "D - Data", "Subjective and objective data from the session."),
            new("A", "A - Assessment", "Interpretation of the data and progress."),
            new("P", "P - Plan", "Interventions and plan for the upcoming period."),
        }),
        new("BIRP", "BIRP", "Behavior, Intervention, Response, Plan", new NoteSection[]
        {
            new("B", "B - Behavior", "The patient's behavior and state during the session."),
            new("I", "I - Intervention", "Techniques and interventions applied by the therapist."),
            new("R", "R - Response", "How the patient responded to the interventions."),
            new("P", "P - Plan", "Plan for further work."),
        }),
        new("GIRP", "GIRP", "Goal, Intervention, Response, Plan", new NoteSection[]
        {
            new("G", "G - Goal", "The therapeutic goal the session addresses."),
            new("I", "I - Intervention", "Interventions applied."),
            new("R", "R - Response", "The patient's response."),
            new("P", "P - Plan", "Plan for further work."),
        }),
        new("PIE", "PIE", "Problem, Intervention, Evaluation", new NoteSection[]
        {
            new("P", "P - Problem", "The problem that was worked on."),
            new("I", "I - Intervention", "What was done."),
            new("E", "E - Evaluation", "Outcome and effect of the intervention."),
        }),
        new("INTAKE", "Intake interview", "Initial assessment of a new patient", new NoteSection[]
        {
            new("REASON", "Reason for referral", "Main complaint in the patient's own words."),
            new("HISTORY", "History", "Personal, family and medical history, previous treatments."),
            new("MSE", "Mental status exam", "Appearance, mood, affect, thought, insight."),
            new("RISK", "Risk assessment", "Risk of self-harm or harm to others."),
            new("GOALS", "Therapy goals", "Agreed-upon goals."),
            new("PLAN", "Treatment plan", "Session frequency, approach, next steps."),
        }),
        new("FREE", "Free-form notes", "No structure", new NoteSection[]
        {
            new("NOTES", "Notes", "Free-form entry."),
        }),
    };

    public static NoteTemplate? Find(string? code) =>
        All.FirstOrDefault(t => string.Equals(t.Code, code, StringComparison.OrdinalIgnoreCase));
}
