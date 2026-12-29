using RLRentalApp.Core.Models.DTOs;
namespace RLRentalApp.Core.Models.ViewModels;
public sealed record StoragePageVm(bool Configured,DriveStatusDto? Connection,IReadOnlyList<StorageJobDto> Jobs);
public sealed record DriveOAuthState(string State,string Verifier,string ActorId,string RootName,DateTimeOffset Expires);
