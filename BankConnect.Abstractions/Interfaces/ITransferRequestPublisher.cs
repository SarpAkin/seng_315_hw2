using BankConnect.Abstractions.Models;

namespace BankConnect.Abstractions.Interfaces;

/// <summary>
/// Messaging layer contract for publishing asynchronous money transfer commands.
/// To be implemented by the Messaging team using Azure Service Bus.
/// </summary>
public interface ITransferRequestPublisher
{
    /// <summary>
    /// Publishes a <see cref="TransferRequestMessage"/> to the transfer queue/topic for asynchronous processing.
    /// </summary>
    /// <param name="msg">The transfer request message payload.</param>
    /// <param name="ct">Cancellation token.</param>
    Task PublishAsync(TransferRequestMessage msg, CancellationToken ct = default);
}

