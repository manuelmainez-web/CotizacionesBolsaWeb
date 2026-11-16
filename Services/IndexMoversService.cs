using CotizacionesBolsaWeb.Models;

namespace CotizacionesBolsaWeb.Services;

public sealed record IndexMover(string IndexName, string IndexSymbol, string CountryCode, string? Name, string? Symbol, decimal? PercentChange, decimal? Price, int Analyzed, int Total);

public sealed record IndexMoversResult(IndexMover? Gainer, IndexMover? Loser, string IndexName, string IndexSymbol, string CountryCode, int Analyzed, int Total);

/// <summary>
/// Calcula, para cada índice, la acción componente que más ha subido y la que más ha bajado en la sesión.
/// Yahoo Finance no ofrece las composiciones de los índices, por lo que se usa una lista incorporada con
/// los componentes principales de los índices habituales. Los índices sin lista (p. ej. VIX) se omiten.
/// </summary>
public sealed class IndexMoversService
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(60);
    private const int MaxParallelRequests = 8;

    private static readonly SemaphoreSlim RefreshLock = new(1, 1);
    private static readonly Dictionary<string, (DateTimeOffset At, List<Quote> Quotes)> QuoteCache = new(StringComparer.OrdinalIgnoreCase);

    private readonly YahooFinanceService _service;

    public IndexMoversService(YahooFinanceService service)
    {
        _service = service;
    }

    public static bool HasConstituents(string indexSymbol) => Constituents.ContainsKey(indexSymbol);

    public async Task<List<IndexMoversResult>> GetMoversAsync(IEnumerable<QuoteConfig> indices, CancellationToken cancellationToken = default)
    {
        var selected = indices
            .Where(i => Constituents.ContainsKey(i.Symbol))
            .ToList();

        var results = new List<IndexMoversResult>();
        foreach (var index in selected)
        {
            var quotes = await GetConstituentQuotesAsync(index.Symbol, cancellationToken);
            var valid = quotes.Where(q => q.PercentChange.HasValue).ToList();
            var total = Constituents[index.Symbol].Count;
            var country = index.CountryCode ?? string.Empty;

            IndexMover? gainer = null;
            IndexMover? loser = null;
            if (valid.Count > 0)
            {
                var best = valid.OrderByDescending(q => q.PercentChange!.Value).First();
                var worst = valid.OrderBy(q => q.PercentChange!.Value).First();
                gainer = new IndexMover(index.Name, index.Symbol, country, best.Name, best.Symbol, best.PercentChange, best.Price, valid.Count, total);
                loser = new IndexMover(index.Name, index.Symbol, country, worst.Name, worst.Symbol, worst.PercentChange, worst.Price, valid.Count, total);
            }

            results.Add(new IndexMoversResult(gainer, loser, index.Name, index.Symbol, country, valid.Count, total));
        }

        return results;
    }

    private async Task<List<Quote>> GetConstituentQuotesAsync(string indexSymbol, CancellationToken cancellationToken)
    {
        lock (QuoteCache)
        {
            if (QuoteCache.TryGetValue(indexSymbol, out var cached) && DateTimeOffset.UtcNow - cached.At < CacheDuration)
            {
                return cached.Quotes;
            }
        }

        await RefreshLock.WaitAsync(cancellationToken);
        try
        {
            lock (QuoteCache)
            {
                if (QuoteCache.TryGetValue(indexSymbol, out var cached) && DateTimeOffset.UtcNow - cached.At < CacheDuration)
                {
                    return cached.Quotes;
                }
            }

            var configs = Constituents[indexSymbol];
            using var gate = new SemaphoreSlim(MaxParallelRequests);
            var tasks = configs.Select(async config =>
            {
                await gate.WaitAsync(cancellationToken);
                try
                {
                    return (await _service.GetQuotesAsync(new[] { config }, cancellationToken)).FirstOrDefault();
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch
                {
                    return null;
                }
                finally
                {
                    gate.Release();
                }
            });

            var quotes = (await Task.WhenAll(tasks)).Where(q => q != null).Select(q => q!).ToList();
            lock (QuoteCache)
            {
                QuoteCache[indexSymbol] = (DateTimeOffset.UtcNow, quotes);
            }

            return quotes;
        }
        finally
        {
            RefreshLock.Release();
        }
    }

    private static List<QuoteConfig> Parse(string country, string data) =>
        data.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Split('|'))
            .Where(parts => parts.Length == 2)
            .Select(parts => new QuoteConfig(parts[1].Trim(), parts[0].Trim(), null, country))
            .ToList();

    private static readonly Dictionary<string, List<QuoteConfig>> Constituents = new(StringComparer.OrdinalIgnoreCase)
    {
        ["^IBEX"] = Parse("ES", """
            ACS.MC|ACS
            ACX.MC|Acerinox
            AENA.MC|Aena
            AMS.MC|Amadeus
            ANA.MC|Acciona
            ANE.MC|Acciona Energía
            BBVA.MC|BBVA
            BKT.MC|Bankinter
            CABK.MC|CaixaBank
            CLNX.MC|Cellnex
            COL.MC|Colonial
            ELE.MC|Endesa
            ENG.MC|Enagás
            FDR.MC|Fluidra
            FER.MC|Ferrovial
            GRF.MC|Grifols
            IAG.MC|IAG
            IBE.MC|Iberdrola
            IDR.MC|Indra
            ITX.MC|Inditex
            LOG.MC|Logista
            MAP.MC|Mapfre
            MRL.MC|Merlin Properties
            MTS.MC|ArcelorMittal
            NTGY.MC|Naturgy
            PUIG.MC|Puig
            RED.MC|Redeia
            REP.MC|Repsol
            ROVI.MC|Rovi
            SAB.MC|Sabadell
            SAN.MC|Santander
            SCYR.MC|Sacyr
            SLR.MC|Solaria
            TEF.MC|Telefónica
            UNI.MC|Unicaja
            """),
        ["^GDAXI"] = Parse("DE", """
            ADS.DE|Adidas
            AIR.DE|Airbus
            ALV.DE|Allianz
            BAS.DE|BASF
            BAYN.DE|Bayer
            BEI.DE|Beiersdorf
            BMW.DE|BMW
            BNR.DE|Brenntag
            CBK.DE|Commerzbank
            CON.DE|Continental
            DTG.DE|Daimler Truck
            DBK.DE|Deutsche Bank
            DB1.DE|Deutsche Börse
            DHL.DE|DHL Group
            DTE.DE|Deutsche Telekom
            EOAN.DE|E.ON
            ENR.DE|Siemens Energy
            FRE.DE|Fresenius
            FME.DE|Fresenius Medical Care
            HNR1.DE|Hannover Rück
            HEI.DE|Heidelberg Materials
            HEN3.DE|Henkel
            IFX.DE|Infineon
            MBG.DE|Mercedes-Benz
            MRK.DE|Merck KGaA
            MTX.DE|MTU Aero Engines
            MUV2.DE|Munich Re
            P911.DE|Porsche AG
            PAH3.DE|Porsche SE
            QIA.DE|Qiagen
            RHM.DE|Rheinmetall
            RWE.DE|RWE
            SAP.DE|SAP
            SHL.DE|Siemens Healthineers
            SIE.DE|Siemens
            SRT3.DE|Sartorius
            SY1.DE|Symrise
            VNA.DE|Vonovia
            VOW3.DE|Volkswagen
            ZAL.DE|Zalando
            """),
        ["^FCHI"] = Parse("FR", """
            AC.PA|Accor
            ACA.PA|Crédit Agricole
            AI.PA|Air Liquide
            AIR.PA|Airbus
            ALO.PA|Alstom
            BN.PA|Danone
            BNP.PA|BNP Paribas
            CA.PA|Carrefour
            CAP.PA|Capgemini
            CS.PA|AXA
            DG.PA|Vinci
            DSY.PA|Dassault Systèmes
            EDEN.PA|Edenred
            EL.PA|EssilorLuxottica
            EN.PA|Bouygues
            ENGI.PA|Engie
            ERF.PA|Eurofins
            GLE.PA|Société Générale
            HO.PA|Thales
            KER.PA|Kering
            LR.PA|Legrand
            MC.PA|LVMH
            ML.PA|Michelin
            OR.PA|L'Oréal
            ORA.PA|Orange
            PUB.PA|Publicis
            RI.PA|Pernod Ricard
            RMS.PA|Hermès
            RNO.PA|Renault
            SAF.PA|Safran
            SAN.PA|Sanofi
            SGO.PA|Saint-Gobain
            STLAP.PA|Stellantis
            STMPA.PA|STMicroelectronics
            SU.PA|Schneider Electric
            TEP.PA|Teleperformance
            TTE.PA|TotalEnergies
            URW.PA|Unibail-Rodamco-Westfield
            VIE.PA|Veolia
            VIV.PA|Vivendi
            WLN.PA|Worldline
            """),
        ["^STOXX50E"] = Parse("EU", """
            ABI.BR|AB InBev
            AD.AS|Ahold Delhaize
            ADS.DE|Adidas
            ADYEN.AS|Adyen
            AI.PA|Air Liquide
            AIR.PA|Airbus
            ALV.DE|Allianz
            ASML.AS|ASML
            BAS.DE|BASF
            BAYN.DE|Bayer
            BBVA.MC|BBVA
            BMW.DE|BMW
            BN.PA|Danone
            BNP.PA|BNP Paribas
            CS.PA|AXA
            DB1.DE|Deutsche Börse
            DG.PA|Vinci
            DHL.DE|DHL Group
            DTE.DE|Deutsche Telekom
            EL.PA|EssilorLuxottica
            ENEL.MI|Enel
            ENI.MI|Eni
            IBE.MC|Iberdrola
            IFX.DE|Infineon
            INGA.AS|ING
            ISP.MI|Intesa Sanpaolo
            ITX.MC|Inditex
            KER.PA|Kering
            MBG.DE|Mercedes-Benz
            MC.PA|LVMH
            MUV2.DE|Munich Re
            NOKIA.HE|Nokia
            OR.PA|L'Oréal
            PRX.AS|Prosus
            RACE.MI|Ferrari
            RI.PA|Pernod Ricard
            RMS.PA|Hermès
            SAF.PA|Safran
            SAN.MC|Santander
            SAN.PA|Sanofi
            SAP.DE|SAP
            SIE.DE|Siemens
            STLAM.MI|Stellantis
            SU.PA|Schneider Electric
            TTE.PA|TotalEnergies
            UCG.MI|UniCredit
            VOW3.DE|Volkswagen
            """),
        ["^DJI"] = Parse("US", """
            AAPL|Apple
            AMGN|Amgen
            AMZN|Amazon
            AXP|American Express
            BA|Boeing
            CAT|Caterpillar
            CRM|Salesforce
            CSCO|Cisco
            CVX|Chevron
            DIS|Disney
            GS|Goldman Sachs
            HD|Home Depot
            HON|Honeywell
            IBM|IBM
            JNJ|Johnson & Johnson
            JPM|JPMorgan Chase
            KO|Coca-Cola
            MCD|McDonald's
            MMM|3M
            MRK|Merck
            MSFT|Microsoft
            NKE|Nike
            NVDA|NVIDIA
            PG|Procter & Gamble
            SHW|Sherwin-Williams
            TRV|Travelers
            UNH|UnitedHealth
            V|Visa
            VZ|Verizon
            WMT|Walmart
            """),
        ["^IXIC"] = Parse("US", """
            AAPL|Apple
            MSFT|Microsoft
            NVDA|NVIDIA
            AMZN|Amazon
            GOOGL|Alphabet
            META|Meta Platforms
            AVGO|Broadcom
            TSLA|Tesla
            COST|Costco
            NFLX|Netflix
            AMD|AMD
            PEP|PepsiCo
            ADBE|Adobe
            CSCO|Cisco
            TMUS|T-Mobile US
            LIN|Linde
            INTU|Intuit
            QCOM|Qualcomm
            AMGN|Amgen
            TXN|Texas Instruments
            ISRG|Intuitive Surgical
            AMAT|Applied Materials
            BKNG|Booking
            HON|Honeywell
            CMCSA|Comcast
            VRTX|Vertex
            ADP|ADP
            PANW|Palo Alto Networks
            GILD|Gilead
            ADI|Analog Devices
            MU|Micron
            LRCX|Lam Research
            SBUX|Starbucks
            MELI|MercadoLibre
            KLAC|KLA
            INTC|Intel
            CRWD|CrowdStrike
            PYPL|PayPal
            MDLZ|Mondelez
            REGN|Regeneron
            SNPS|Synopsys
            CDNS|Cadence
            MAR|Marriott
            ORLY|O'Reilly Automotive
            CTAS|Cintas
            ABNB|Airbnb
            WDAY|Workday
            FTNT|Fortinet
            ADSK|Autodesk
            PDD|PDD Holdings
            """),
        ["^GSPC"] = Parse("US", """
            AAPL|Apple
            MSFT|Microsoft
            NVDA|NVIDIA
            AMZN|Amazon
            GOOGL|Alphabet
            META|Meta Platforms
            BRK-B|Berkshire Hathaway
            AVGO|Broadcom
            TSLA|Tesla
            LLY|Eli Lilly
            JPM|JPMorgan Chase
            V|Visa
            UNH|UnitedHealth
            XOM|Exxon Mobil
            MA|Mastercard
            COST|Costco
            HD|Home Depot
            PG|Procter & Gamble
            JNJ|Johnson & Johnson
            ABBV|AbbVie
            WMT|Walmart
            NFLX|Netflix
            BAC|Bank of America
            CRM|Salesforce
            ORCL|Oracle
            CVX|Chevron
            KO|Coca-Cola
            MRK|Merck
            AMD|AMD
            CSCO|Cisco
            PEP|PepsiCo
            TMO|Thermo Fisher
            ACN|Accenture
            LIN|Linde
            MCD|McDonald's
            ADBE|Adobe
            ABT|Abbott
            WFC|Wells Fargo
            DIS|Disney
            GE|GE Aerospace
            IBM|IBM
            CAT|Caterpillar
            QCOM|Qualcomm
            VZ|Verizon
            INTU|Intuit
            TXN|Texas Instruments
            AMGN|Amgen
            PM|Philip Morris
            NOW|ServiceNow
            GS|Goldman Sachs
            """),
        ["^N225"] = Parse("JP", """
            9983.T|Fast Retailing
            8035.T|Tokyo Electron
            9984.T|SoftBank Group
            6857.T|Advantest
            4063.T|Shin-Etsu Chemical
            6954.T|Fanuc
            6367.T|Daikin
            8306.T|Mitsubishi UFJ
            7974.T|Nintendo
            6758.T|Sony
            7203.T|Toyota
            9433.T|KDDI
            6098.T|Recruit
            4519.T|Chugai Pharmaceutical
            6861.T|Keyence
            8316.T|Sumitomo Mitsui FG
            8058.T|Mitsubishi Corp
            8001.T|Itochu
            8031.T|Mitsui & Co
            6501.T|Hitachi
            9432.T|NTT
            4502.T|Takeda
            6902.T|Denso
            7267.T|Honda
            6594.T|Nidec
            4568.T|Daiichi Sankyo
            8766.T|Tokio Marine
            6981.T|Murata
            7741.T|Hoya
            6762.T|TDK
            4543.T|Terumo
            6702.T|Fujitsu
            6503.T|Mitsubishi Electric
            6146.T|Disco
            7011.T|Mitsubishi Heavy
            8411.T|Mizuho FG
            5401.T|Nippon Steel
            9434.T|SoftBank Corp
            6723.T|Renesas
            """),
        ["^HSI"] = Parse("HK", """
            0700.HK|Tencent
            9988.HK|Alibaba
            3690.HK|Meituan
            1299.HK|AIA
            0939.HK|CCB
            1398.HK|ICBC
            0005.HK|HSBC
            0941.HK|China Mobile
            1810.HK|Xiaomi
            3988.HK|Bank of China
            0388.HK|HKEX
            2318.HK|Ping An
            9618.HK|JD.com
            1211.HK|BYD
            0883.HK|CNOOC
            0857.HK|PetroChina
            0386.HK|Sinopec
            0001.HK|CK Hutchison
            0016.HK|Sun Hung Kai
            0002.HK|CLP Holdings
            0003.HK|HK & China Gas
            0011.HK|Hang Seng Bank
            0027.HK|Galaxy Entertainment
            0066.HK|MTR
            0267.HK|CITIC
            0688.HK|China Overseas
            0762.HK|China Unicom
            0823.HK|Link REIT
            0960.HK|Longfor
            1088.HK|China Shenhua
            1093.HK|CSPC Pharma
            1113.HK|CK Asset
            1177.HK|Sino Biopharm
            1928.HK|Sands China
            2020.HK|Anta Sports
            2269.HK|WuXi Biologics
            2319.HK|Mengniu Dairy
            2331.HK|Li Ning
            2388.HK|BOC Hong Kong
            2628.HK|China Life
            6690.HK|Haier Smart Home
            9633.HK|Nongfu Spring
            9888.HK|Baidu
            9961.HK|Trip.com
            9999.HK|NetEase
            """)
    };
}
