namespace RottenPotatoes.Data.Mongo;

/// <summary>
/// Collection "counters": én tæller pr. collection, fx { _id: "movies", value: 5000 }.
/// value er det senest uddelte id. Bruges til nye dokumenter, fordi vores _id er
/// MySQL's heltals-id og ikke et ObjectId.
/// </summary>
public class CounterDocument
{
    /// <summary>_id = navnet på den collection, tælleren hører til.</summary>
    public string Id { get; set; } = string.Empty;

    public int Value { get; set; }
}
