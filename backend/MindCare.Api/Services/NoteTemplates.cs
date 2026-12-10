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
        new("SOAP", "SOAP", "Subjektivno, Objektivno, Procena, Plan", new NoteSection[]
        {
            new("S", "S - Subjektivno", "Šta pacijent navodi: tegobe, osećanja, citati."),
            new("O", "O - Objektivno", "Zapažanja terapeuta: ponašanje, afekat, izgled, test rezultati."),
            new("A", "A - Procena", "Klinička procena i tumačenje, napredak ka ciljevima."),
            new("P", "P - Plan", "Sledeći koraci, domaći zadatak, termin sledeće sesije."),
        }),
        new("DAP", "DAP", "Podaci, Procena, Plan", new NoteSection[]
        {
            new("D", "D - Podaci", "Subjektivni i objektivni podaci sa sesije."),
            new("A", "A - Procena", "Tumačenje podataka i napredak."),
            new("P", "P - Plan", "Intervencije i plan za naredni period."),
        }),
        new("BIRP", "BIRP", "Ponašanje, Intervencija, Odgovor, Plan", new NoteSection[]
        {
            new("B", "B - Ponašanje", "Ponašanje i stanje pacijenta tokom sesije."),
            new("I", "I - Intervencija", "Tehnike i intervencije koje je terapeut primenio."),
            new("R", "R - Odgovor", "Kako je pacijent reagovao na intervencije."),
            new("P", "P - Plan", "Plan daljeg rada."),
        }),
        new("GIRP", "GIRP", "Cilj, Intervencija, Odgovor, Plan", new NoteSection[]
        {
            new("G", "G - Cilj", "Terapijski cilj na koji se sesija odnosi."),
            new("I", "I - Intervencija", "Primenjene intervencije."),
            new("R", "R - Odgovor", "Odgovor pacijenta."),
            new("P", "P - Plan", "Plan daljeg rada."),
        }),
        new("PIE", "PIE", "Problem, Intervencija, Evaluacija", new NoteSection[]
        {
            new("P", "P - Problem", "Problem na kome se radilo."),
            new("I", "I - Intervencija", "Šta je urađeno."),
            new("E", "E - Evaluacija", "Rezultat i efekat intervencije."),
        }),
        new("INTAKE", "Prvi intervju (Intake)", "Inicijalna procena novog pacijenta", new NoteSection[]
        {
            new("REASON", "Razlog dolaska", "Glavna tegoba svojim rečima pacijenta."),
            new("HISTORY", "Anamneza", "Lična, porodična i medicinska istorija, prethodni tretmani."),
            new("MSE", "Psihički status", "Izgled, raspoloženje, afekat, mišljenje, uvid."),
            new("RISK", "Procena rizika", "Rizik od samopovređivanja ili povređivanja drugih."),
            new("GOALS", "Ciljevi terapije", "Dogovoreni ciljevi."),
            new("PLAN", "Plan tretmana", "Učestalost sesija, pristup, naredni koraci."),
        }),
        new("FREE", "Slobodne beleške", "Bez strukture", new NoteSection[]
        {
            new("NOTES", "Beleške", "Slobodan unos."),
        }),
    };

    public static NoteTemplate? Find(string? code) =>
        All.FirstOrDefault(t => string.Equals(t.Code, code, StringComparison.OrdinalIgnoreCase));
}
