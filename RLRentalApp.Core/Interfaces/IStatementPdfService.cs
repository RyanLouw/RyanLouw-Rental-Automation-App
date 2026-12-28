using RLRentalApp.Core.Models.DTOs;
namespace RLRentalApp.Core.Interfaces;
public interface IStatementPdfService
{
    byte[] Generate(StatementDto statement);
}
