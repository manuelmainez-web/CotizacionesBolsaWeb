namespace CotizacionesBolsaWeb.Models;

/// <summary>
/// Foto diaria del patrimonio. <paramref name="Date"/> en formato yyyy-MM-dd.
/// <paramref name="IngTotal"/>/<paramref name="TrTotal"/> son los importes totales de ING Direct y Trade Republic e
/// <paramref name="IngReferencia"/>/<paramref name="TrReferencia"/> el "Importe de referencia para Rendimiento
/// temporal" vigente ese día en cada broker (nulo si no había ninguno).
/// </summary>
public sealed record PortfolioSnapshot(
    string Date,
    decimal Total,
    decimal Positions,
    decimal CheckingAccounts,
    decimal Cash,
    decimal Invested,
    decimal? IngTotal = null,
    decimal? IngReferencia = null,
    decimal? TrTotal = null,
    decimal? TrReferencia = null);
