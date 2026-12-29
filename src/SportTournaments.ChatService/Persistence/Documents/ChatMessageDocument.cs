using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace SportTournaments.ChatService.Persistence.Documents;

public sealed class ChatMessageDocument
{
    [BsonId]
    public ObjectId Id { get; set; }

    [BsonElement("clientMessageId")]
    [BsonGuidRepresentation(GuidRepresentation.Standard)]
    public Guid ClientMessageId { get; set; }

    [BsonElement("tournamentId")]
    [BsonGuidRepresentation(GuidRepresentation.Standard)]
    public Guid TournamentId { get; set; }

    [BsonElement("senderUserId")]
    [BsonGuidRepresentation(GuidRepresentation.Standard)]
    public Guid SenderUserId { get; set; }

    [BsonElement("senderDisplayName")]
    public string SenderDisplayName { get; set; } = string.Empty;

    [BsonElement("text")]
    public string Text { get; set; } = string.Empty;

    [BsonElement("sentAtUtc")]
    public DateTime SentAtUtc { get; set; }
}
