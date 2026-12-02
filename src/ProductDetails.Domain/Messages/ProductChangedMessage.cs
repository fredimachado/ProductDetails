using ProductDetails.Domain.Messaging;

namespace ProductDetails.Domain.Messages;

[Message("product")]
public sealed record ProductChangedMessage(string Stockcode) : IBusMessage;
