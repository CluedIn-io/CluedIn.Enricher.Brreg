// --------------------------------------------------------------------------------------------------------------------
// <copyright file="BrregExternalSearchProvider.cs" company="Clued In">
//   Copyright Clued In
// </copyright>
// <summary>
//   Defines the BrregExternalSearchProvider type.
// </summary>
// --------------------------------------------------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using CluedIn.Core;
using CluedIn.Core.Connectors;
using CluedIn.Core.Data;
using CluedIn.Core.Data.Parts;
using CluedIn.Core.Data.Relational;
using CluedIn.Core.ExternalSearch;
using CluedIn.Core.Providers;
using CluedIn.Crawling.Helpers;
using CluedIn.ExternalSearch.Filters;
using CluedIn.ExternalSearch.Provider;
using CluedIn.ExternalSearch.Providers.Bregg.Models;
using CluedIn.ExternalSearch.Providers.Bregg.Net;
using CluedIn.ExternalSearch.Providers.Bregg.Vocabularies;
using Newtonsoft.Json;
using RestSharp;
using EntityType = CluedIn.Core.Data.EntityType;

namespace CluedIn.ExternalSearch.Providers.Bregg
{
    /// <summary>The brreg external search provider.</summary>
    /// <seealso cref="CluedIn.ExternalSearch.ExternalSearchProviderBase" />
    public class BrregExternalSearchProvider : ExternalSearchProviderBase, IExtendedEnricherMetadata, IConfigurableExternalSearchProvider, IExternalSearchProviderWithVerifyConnection
    {
        private static readonly EntityType[] DefaultAcceptedEntityTypes = { EntityType.Organization };

        // RestSharp major-version break: CluedIn 4.7/4.8 (net6.0) resolve RestSharp 106.x
        // (Method.GET, uppercase enum); CluedIn 5.0+ (net10.0) resolve RestSharp 114.x
        // (Method.Get, PascalCase).
#if CLUEDIN_V50
        private const Method HttpGetMethod = Method.Get;
#else
        private const Method HttpGetMethod = Method.GET;
#endif

        /**********************************************************************************************************
         * CONSTRUCTORS
         **********************************************************************************************************/

            /// <summary>Initializes a new instance of the <see cref="BrregExternalSearchProvider"/> class.</summary>
        public BrregExternalSearchProvider()
            : base(Constants.ProviderId, DefaultAcceptedEntityTypes)
        {
        }

        /**********************************************************************************************************
         * METHODS
         **********************************************************************************************************/

        public IEnumerable<EntityType> Accepts(IDictionary<string, object> config, IProvider provider) => this.Accepts(config);

        private IEnumerable<EntityType> Accepts(IDictionary<string, object> config)
        {
            if (config != null)
            {
                var breggExternalSearchJobData = new BrregExternalSearchJobData(config);
                if (!string.IsNullOrWhiteSpace(breggExternalSearchJobData.AcceptedEntityType))
                    return new EntityType[] { breggExternalSearchJobData.AcceptedEntityType };
            }

            // Fallback to default accepted entity types
            return DefaultAcceptedEntityTypes;
        }

        private bool Accepts(IDictionary<string, object> config, EntityType entityTypeToEvaluate)
        {
            var configurableAcceptedEntityTypes = this.Accepts(config).ToArray();

            return configurableAcceptedEntityTypes.Any(entityTypeToEvaluate.Is);
        }

        public IEnumerable<IExternalSearchQuery> BuildQueries(ExecutionContext context, IExternalSearchRequest request, IDictionary<string, object> config, IProvider provider)
        {
            if (!this.Accepts(config, request.EntityMetaData.EntityType))
                yield break;

            var existingResults = request.GetQueryResults<BrregOrganization>(this).ToList();

            bool NameFilter(string value) => OrganizationFilters.NameFilter(context, value);
            bool BrregFilter(string value) => existingResults.Any(r => string.Equals(r.Data.BrregNumber.ToString(CultureInfo.InvariantCulture), value, StringComparison.InvariantCultureIgnoreCase));

            var postFixes = new[] { "A/S", "AS", "ASA", "I/S", "IS", "K/S", "KS", "ENK", "ANS", "NUF", "P/S", "PS", "Enkeltpersonforetak", "Ansvarlig Selskap", "Aksjeselskap", "Norskregistrert utenlandsk foretak" }.Select(v => v.ToLowerInvariant()).ToHashSet();
            var contains = new[] { " no", "no ", "norway", "norge", "norsk", "æ", "ø", "å" }.Select(v => v.ToLowerInvariant()).ToHashSet();

            // Query Input.
            var entityType = request.EntityMetaData.EntityType;
            var entityName = !string.IsNullOrEmpty(request.EntityMetaData.Name) ? request.EntityMetaData.Name : request.EntityMetaData.DisplayName;

            var brregExternalSearchJobData = new BrregExternalSearchJobData(config);

            var name = request.QueryParameters.GetValue(Core.Data.Vocabularies.Vocabularies.CluedInOrganization.OrganizationName, new HashSet<string>());
            var countryCode = request.QueryParameters.GetValue(Core.Data.Vocabularies.Vocabularies.CluedInOrganization.AddressCountryCode, new HashSet<string>());
            var website = request.QueryParameters.GetValue(Core.Data.Vocabularies.Vocabularies.CluedInOrganization.Website, new HashSet<string>());

            if (!string.IsNullOrWhiteSpace(brregExternalSearchJobData.NameVocabularyKey))
                name = request.QueryParameters.GetValue<string, HashSet<string>>(brregExternalSearchJobData.NameVocabularyKey, new HashSet<string>());

            if (!string.IsNullOrWhiteSpace(brregExternalSearchJobData.CountryCodeVocabularyKey))
                countryCode = request.QueryParameters.GetValue<string, HashSet<string>>(brregExternalSearchJobData.CountryCodeVocabularyKey, new HashSet<string>());

            if (!string.IsNullOrWhiteSpace(brregExternalSearchJobData.WebsiteVocabularyKey))
                website = request.QueryParameters.GetValue<string, HashSet<string>>(brregExternalSearchJobData.WebsiteVocabularyKey, new HashSet<string>());

            bool CountryFilter(string c) => c.Equals("no", StringComparison.OrdinalIgnoreCase)
                                         || c.Equals("NOR", StringComparison.OrdinalIgnoreCase)
                                         || c.Equals("Norway", StringComparison.OrdinalIgnoreCase)
                                         || c.Equals("Norge", StringComparison.OrdinalIgnoreCase);

            var namePostFixFilter = BrregExternalSearchProviderUtil.NamePostFixFilter(countryCode, CountryFilter, contains, name, postFixes);

            if (countryCode != null && countryCode.Any(CountryFilter))
            {
                namePostFixFilter = value => false;
            }

            var queriesGenerated = false;
            var brregId = request.QueryParameters.GetValue(Core.Data.Vocabularies.Vocabularies.CluedInOrganization.CodesBrreg, new HashSet<string>());

            if (!string.IsNullOrWhiteSpace(brregExternalSearchJobData.BrregCodeVocabularyKey))
                brregId = request.QueryParameters.GetValue<string, HashSet<string>>(brregExternalSearchJobData.BrregCodeVocabularyKey, new HashSet<string>());

            if (brregId != null && brregId.Any())
            {
                var values = brregId;

                foreach (var value in values.Where(v => !BrregFilter(v)))
                {
                    queriesGenerated = true;
                    yield return new ExternalSearchQuery(this, entityType, ExternalSearchQueryParameter.Identifier, value);
                }
            }

            if (website != null && website.Any())
            {
                var hosts = website.Where(UriUtility.IsValid).Select(u => new Uri(u).Host.ToLowerInvariant()).Distinct();

                if (hosts.Any(h => DomainName.TryParse(h, out var domain) && string.Equals(DomainName.GetTopLevelDomain(domain), "no", StringComparison.InvariantCultureIgnoreCase)))
                    namePostFixFilter = value => false;
            }

            if (name != null && name.Any())
            {
                var values = name;

                foreach (var value in values.Where(v => !NameFilter(v) && !namePostFixFilter(v)))
                {
                    queriesGenerated = true;
                    yield return new ExternalSearchQuery(this, entityType, ExternalSearchQueryParameter.Name, value);
                }
            }

            // Throw error when queries not generated
            ThrowExceptions(queriesGenerated, brregId, name, entityName, brregExternalSearchJobData);
        }

        public IEnumerable<IExternalSearchQueryResult> ExecuteSearch(ExecutionContext context, IExternalSearchQuery query, IDictionary<string, object> config, IProvider provider)
        {
            var client = new RestClient("https://data.brreg.no/enhetsregisteret");
            RestRequest request;

            if (query.QueryParameters.ContainsKey(ExternalSearchQueryParameter.Identifier))
            {
                var id = query.QueryParameters[ExternalSearchQueryParameter.Identifier].FirstOrDefault();

                request = new RestRequest($"api/enheter/{id}", HttpGetMethod) {
                    OnBeforeDeserialization = resp => { resp.ContentType = "application/json"; }
                };

                var response = client.Execute(request);

                switch (response.StatusCode)
                {
                    case HttpStatusCode.OK:
                    {
                        var org = JsonConvert.DeserializeObject<BrregOrganization>(response.Content);
                        if (org != null)
                        {
                            if (org.BrregNumber == 0 && string.IsNullOrEmpty(org.Name))
                                yield break;

                            yield return new ExternalSearchQueryResult<BrregOrganization>(query, org);
                        }

                        break;
                    }
                    default:
                    {
                        if (response.ErrorException != null)
                            throw new AggregateException(response.ErrorException.Message, response.ErrorException);

                        throw new ApplicationException("Could not execute external search query - StatusCode:" + response.StatusCode + "; Content: " + response.Content);
                    }
                }
            }

            if (query.QueryParameters.ContainsKey(ExternalSearchQueryParameter.Name))
            {
                var name = query.QueryParameters[ExternalSearchQueryParameter.Name].FirstOrDefault();
                if (!string.IsNullOrEmpty(name))
                {
                    request = new RestRequest($"api/enheter?page=0&size=30&navn={name}", HttpGetMethod) {
                        OnBeforeDeserialization = resp => { resp.ContentType = "application/json"; }
                    };

                    var response = client.Execute(request);

                    switch (response.StatusCode)
                    {
                        case HttpStatusCode.OK:
                        {
                            var root = JsonConvert.DeserializeObject<RootBrregOrganization>(response.Content);
                            if (root?.Embedded?.Data != null)
                            {
                                foreach (var org in root.Embedded.Data)
                                {
                                    if (org.BrregNumber == 0 && string.IsNullOrEmpty(org.Name))
                                        continue;

                                    yield return new ExternalSearchQueryResult<BrregOrganization>(query, org);
                                }
                            }

                            break;
                        }
                        default:
                        {
                            if (response.ErrorException != null)
                                throw new AggregateException(response.ErrorException.Message, response.ErrorException);
                            else
                                throw new ApplicationException("Could not execute external search query - StatusCode:" + response.StatusCode + "; Content: " + response.Content);
                        }
                    }
                }
            }
        }

        public IEnumerable<Clue> BuildClues(ExecutionContext context, IExternalSearchQuery query, IExternalSearchQueryResult result, IExternalSearchRequest request, IDictionary<string, object> config, IProvider provider)
        {
            var resultItem = result.As<BrregOrganization>();

            if (resultItem.Data.BrregNumber == 0)
                return null;

            var code = new EntityCode(request.EntityMetaData.OriginEntityCode.Type, "brreg", resultItem.Data.BrregNumber);
            var clue = new Clue(code, context.Organization);
            PopulateMetadata(clue.Data.EntityData, resultItem, request, config);

            return new[] { clue };
        }

        public IEntityMetadata GetPrimaryEntityMetadata(ExecutionContext context, IExternalSearchQueryResult result, IExternalSearchRequest request, IDictionary<string, object> config, IProvider provider)
        {
            var resultItem = result.As<BrregOrganization>();
            return CreateMetadata(resultItem, request, config);
        }

        public override IPreviewImage GetPrimaryEntityPreviewImage(
            ExecutionContext context,
            IExternalSearchQueryResult result,
            IExternalSearchRequest request)
        {
            // Note: This needs to be cleaned up, but since config and provider is not used in GetPrimaryEntityMetadata this is fine.
            var dummyConfig = new Dictionary<string, object>();
            var dummyProvider = new DefaultExternalSearchProviderProvider(context.ApplicationContext, this);

            return GetPrimaryEntityPreviewImage(context, result, request, dummyConfig, dummyProvider);
        }

        public IPreviewImage GetPrimaryEntityPreviewImage(ExecutionContext context, IExternalSearchQueryResult result, IExternalSearchRequest request, IDictionary<string, object> config, IProvider provider)
        {
            return null;
        }

        public ConnectionVerificationResult VerifyConnection(ExecutionContext context, IReadOnlyDictionary<string, object> config)
        {
            var client = new RestClient("https://data.brreg.no/enhetsregisteret/");

            RestRequest request = new RestRequest("api/enheter/912406652", HttpGetMethod)
            {
                OnBeforeDeserialization = resp => { resp.ContentType = "application/json"; }
            };
            var searchByBrregCodeResponse = client.Execute(request);

            if (!searchByBrregCodeResponse.IsSuccessful) 
            {
                return ConstructVerifyConnectionResponse(searchByBrregCodeResponse);
            }

            request = new RestRequest($"api/enheter?page=0&size=30&navn=Google", HttpGetMethod)
            {
                OnBeforeDeserialization = resp => { resp.ContentType = "application/json"; }
            };

            var searchByNameResponse = client.Execute(request);

            return ConstructVerifyConnectionResponse(searchByNameResponse);
        }

#if CLUEDIN_V50
        private ConnectionVerificationResult ConstructVerifyConnectionResponse(RestResponse response)
#else
        private ConnectionVerificationResult ConstructVerifyConnectionResponse(IRestResponse response)
#endif
        {
            var errorMessageBase = $"{Constants.ProviderName} returned \"{(int)response.StatusCode} {response.StatusDescription}\".";
            if (response.ErrorException != null)
                return new ConnectionVerificationResult(false, $"{errorMessageBase} {(!string.IsNullOrWhiteSpace(response.ErrorException.Message) ? response.ErrorException.Message : "This could be due to breaking changes in the external system")}.");

            if (response.StatusCode is HttpStatusCode.Unauthorized)
                return new ConnectionVerificationResult(false, $"{errorMessageBase} This could be due to invalid API key.");

            var regex = new Regex(@"\<(html|head|body|div|span|img|p\>|a href)", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.IgnorePatternWhitespace);
            var isHtml = regex.IsMatch(response.Content);

            string errorMessage = response.IsSuccessful ? string.Empty
                : string.IsNullOrWhiteSpace(response.Content) || isHtml
                    ? $"{errorMessageBase} This could be due to breaking changes in the external system."
                    : $"{errorMessageBase} {response.Content}.";

            return new ConnectionVerificationResult(response.IsSuccessful, errorMessage);
        }

        private IEntityMetadata CreateMetadata(IExternalSearchQueryResult<BrregOrganization> resultItem, IExternalSearchRequest request, IDictionary<string, object> config)
        {
            var metadata = new EntityMetadataPart();

            PopulateMetadata(metadata, resultItem, request, config);

            return metadata;
        }

        public void PopulateMetadata(IEntityMetadata metadata, IExternalSearchQueryResult<BrregOrganization> resultItem, IExternalSearchRequest request, IDictionary<string, object> config)
        {
            var code = new EntityCode(request.EntityMetaData.OriginEntityCode.Type, "brreg", resultItem.Data.BrregNumber);
            var jobData = new BrregExternalSearchJobData(config);

            metadata.EntityType       = request.EntityMetaData.EntityType;
            metadata.Name             = request.EntityMetaData.Name;
            metadata.OriginEntityCode = code;
            metadata.Codes.Add(request.EntityMetaData.OriginEntityCode);

            Uri uri = null;

            if (!string.IsNullOrEmpty(resultItem.Data.Links) && BrregExternalSearchProviderUtil.IsJson(resultItem.Data.Links))
            {
                if (BrregExternalSearchProviderUtil.CanDeserializeTo<SelfLink>(resultItem.Data.Links))
                {
                    var selfLink = JsonUtility.Deserialize<SelfLink>(resultItem.Data.Links);

                    if (selfLink.Self.Href != null)
                        uri = new Uri(selfLink.Self.Href);
                }
                else if (BrregExternalSearchProviderUtil.CanDeserializeTo<List<Link>>(resultItem.Data.Links))
                {
                    var linkList = JsonUtility.Deserialize<List<Link>>(resultItem.Data.Links);

                    var link = linkList?.FirstOrDefault(p => p.Rel == "self");

                    if (link != null)
                        uri = new Uri(link.Href);
                }
            }

            if (uri != null)
                metadata.Uri = uri;

            metadata.Properties[BrregVocabulary.Organization.BrregNumber]      = resultItem.Data.BrregNumber.PrintIfAvailable();
            metadata.Properties[BrregVocabulary.Organization.FoundedDate]      = resultItem.Data.FoundedDate.PrintIfAvailable();
            metadata.Properties[BrregVocabulary.Organization.RegistrationDate] = resultItem.Data.RegistrationDate.PrintIfAvailable();
            metadata.Properties[BrregVocabulary.Organization.OrganizationType] = resultItem.Data.OrganisationType.PrintIfAvailable();

            if (resultItem.Data.OrganisationType != null && BrregExternalSearchProviderUtil.IsJson(resultItem.Data.OrganisationType))
            {
                var fullValue = JsonUtility.Deserialize<OrganizationType>(resultItem.Data.OrganisationType);

                metadata.Properties[BrregVocabulary.Organization.OrganizationTypeFull] = fullValue.FullNameForCode;
                metadata.Properties[BrregVocabulary.Organization.OrganizationType]     = fullValue.Code;
            }
            else
                metadata.Properties[BrregVocabulary.Organization.OrganizationType] = resultItem.Data.OrganisationType.PrintIfAvailable();

            if (resultItem.Data.PostAddress != null)
                PopulateAddress(metadata, BrregVocabulary.Organization.Address, resultItem.Data.PostAddress);

            if ((resultItem.Data.BusinessAddress != null) && resultItem.Data.BusinessAddress != resultItem.Data.PostAddress)
                PopulateAddress(metadata, BrregVocabulary.Organization.BusinessAddress, resultItem.Data.BusinessAddress);

            metadata.Properties[BrregVocabulary.Organization.OrganizationTypeFull]          = resultItem.Data.OrganisationType.PrintIfAvailable();
            metadata.Properties[BrregVocabulary.Organization.VoluntaryRegistered]           = resultItem.Data.VoluntaryRegisteredBool.PrintIfAvailable();
            metadata.Properties[BrregVocabulary.Organization.RegisteredImGoodsRegister]     = resultItem.Data.RegistredImGoodsRegisterBool.PrintIfAvailable();
            metadata.Properties[BrregVocabulary.Organization.RegisteredBusinessRegister]    = resultItem.Data.RegistredBusinessRegisterBool.PrintIfAvailable();
            metadata.Properties[BrregVocabulary.Organization.RegisteredFoundingRegister]    = resultItem.Data.RegisteredFoundingRegisterBool.PrintIfAvailable();
            metadata.Properties[BrregVocabulary.Organization.NumberEmployees]               = resultItem.Data.NumberEmployees.PrintIfAvailable();
            metadata.Properties[BrregVocabulary.Organization.BankruptBool]                  = resultItem.Data.BankruptBool.PrintIfAvailable();
            metadata.Properties[BrregVocabulary.Organization.UnderLiquidation]              = resultItem.Data.UnderLiquidationBool.PrintIfAvailable();
            metadata.Properties[BrregVocabulary.Organization.UnderLiquidationOrDissolution] = resultItem.Data.UnderLiquidationOrDissolutionBool.PrintIfAvailable();
            metadata.Properties[BrregVocabulary.Organization.BrregUrl]                      = uri.PrintIfAvailable();
            metadata.Properties[BrregVocabulary.Organization.IndustryCode]                  = resultItem.Data.IndustryCode1?.Code.PrintIfAvailable();
            metadata.Properties[BrregVocabulary.Organization.IndustryDescription]           = resultItem.Data.IndustryCode1?.Description.PrintIfAvailable();
            metadata.Properties[BrregVocabulary.Organization.InstitutionSectorCode]         = resultItem.Data.InstitutionSectorCode?.Code.PrintIfAvailable();
            metadata.Properties[BrregVocabulary.Organization.InstitutionSectorDescription]  = resultItem.Data.InstitutionSectorCode?.Description.PrintIfAvailable();
            metadata.Properties[BrregVocabulary.Organization.LanguageVariant]               = resultItem.Data.LanguageVariant.PrintIfAvailable();
            metadata.Properties[BrregVocabulary.Organization.LatestFiledAnnualAccounts]     = resultItem.Data.LatestFiledAnnualAccounts.PrintIfAvailable();
            metadata.Properties[BrregVocabulary.Organization.Website]                       = resultItem.Data.Website.PrintIfAvailable();
            metadata.Properties[BrregVocabulary.Organization.Name]                          = resultItem.Data.Name.PrintIfAvailable();
            metadata.Properties[BrregVocabulary.Organization.OrgformCode]                   = resultItem.Data.Orgform?.Kode.PrintIfAvailable();
            metadata.Properties[BrregVocabulary.Organization.OrgformDescription]            = resultItem.Data.Orgform?.Beskrivelse.PrintIfAvailable();
            metadata.Properties[BrregVocabulary.Organization.HasRegisteredNumberOfEmployees] = resultItem.Data.HasRegisteredNumberOfEmployees.PrintIfAvailable();
            metadata.Properties[BrregVocabulary.Organization.VatRegistrationDate]           = resultItem.Data.VatRegistrationDate.PrintIfAvailable();
            metadata.Properties[BrregVocabulary.Organization.VatRegistrationDateEntityRegister] = resultItem.Data.VatRegistrationDateEntityRegister.PrintIfAvailable();
            metadata.Properties[BrregVocabulary.Organization.Activities]                    = resultItem.Data.Activities.PrintIfAvailable(v => string.Join(", ", v));
            metadata.Properties[BrregVocabulary.Organization.RegisteredInPartyRegister]     = resultItem.Data.RegisteredInPartyRegisterBool.PrintIfAvailable();
            metadata.Properties[BrregVocabulary.Organization.Endorsements]                  = resultItem.Data.Endorsements.PrintIfAvailable(v => string.Join(", ", v.Where(e => !string.IsNullOrWhiteSpace(e.Text)).Select(e => e.Text)));
            metadata.Properties[BrregVocabulary.Organization.IsPartOfCorporateGroup]        = resultItem.Data.IsPartOfCorporateGroup.PrintIfAvailable();
            metadata.Properties[BrregVocabulary.Organization.ResponseClass]                 = resultItem.Data.ResponseClass.PrintIfAvailable();

            PopulateHistoricalNames(metadata, resultItem.Data.HistoricalNames);
        }

        private static void PopulateHistoricalNames(IEntityMetadata metadata, List<HistoricalName> historicalNames)
        {
            if (historicalNames == null)
                return;

            var vocabulary = BrregVocabulary.Organization;

            var names = historicalNames
                .Where(h => !string.IsNullOrWhiteSpace(h?.Name))
                .Take(BrregOrganizationVocabulary.MaxHistoricalNames)
                .ToList();

            for (var i = 0; i < names.Count; i++)
            {
                metadata.Properties[vocabulary.HistoricalName[i]] = names[i].Name.Trim();

                var period = BrregExternalSearchProviderUtil.FormatHistoricalNameDate(names[i].FromDate, names[i].ToDate);
                if (period != null)
                    metadata.Properties[vocabulary.HistoricalNameDate[i]] = period;
            }
        }

        private static void PopulateAddress(IEntityMetadata metadata, BrregAddressVocabulary vocabulary, PostAddress address)
        {
            metadata.Properties[vocabulary.CountryCode]        = address.CountryCode.PrintIfAvailable();
            metadata.Properties[vocabulary.PostalCode]         = address.PostalCode.PrintIfAvailable();
            metadata.Properties[vocabulary.Country]            = address.Country.PrintIfAvailable();
            metadata.Properties[vocabulary.Municipality]       = address.Municipality.PrintIfAvailable();
            metadata.Properties[vocabulary.MunicipalityNumber] = address.MunicipalityNumber.PrintIfAvailable();
            metadata.Properties[vocabulary.Address]            = address.Address.PrintIfAvailable(v => string.Join(Environment.NewLine, v));
            metadata.Properties[vocabulary.PostalArea]         = address.PostalArea.PrintIfAvailable();
        }

        private static void ThrowExceptions(bool queriesGenerated, HashSet<string> brregId, HashSet<string> name, string entityName, BrregExternalSearchJobData brregExternalSearchJobData)
        {
            switch (queriesGenerated)
            {
                case false when !string.IsNullOrWhiteSpace(brregExternalSearchJobData.BrregCodeVocabularyKey) && string.IsNullOrWhiteSpace(brregExternalSearchJobData.NameVocabularyKey) && !brregId.Any():
                    throw new Exception($"Unable to generate queries for {entityName}. Brreg code is empty.");
                case false when !brregId.Any() && name.Any():
                    throw new Exception($"Unable to generate queries for {entityName}. Name must include a Norwegian company suffix or keyword, or the website/country must indicate Norway. Please refer to https://documentation.cluedin.net/preparation/enricher/brreg");
                case false when !brregId.Any() && !name.Any():
                    throw new Exception($"Unable to generate queries for {entityName}. Both Brreg code and name are empty.");
            }
        }

        // Since this is a configurable external search provider, theses methods should never be called
        public override IEnumerable<IExternalSearchQuery> BuildQueries(ExecutionContext context, IExternalSearchRequest request) => BuildQueries(context, request, null, null).AsEnumerable();
        public override bool Accepts(EntityType entityType) => throw new NotSupportedException();
        public override IEnumerable<IExternalSearchQueryResult> ExecuteSearch(ExecutionContext context, IExternalSearchQuery query) => throw new NotSupportedException();
        public override IEnumerable<Clue> BuildClues(ExecutionContext context, IExternalSearchQuery query, IExternalSearchQueryResult result, IExternalSearchRequest request) => BuildClues(context, query, result, request, null, null);
        public override IEntityMetadata GetPrimaryEntityMetadata(ExecutionContext context, IExternalSearchQueryResult result, IExternalSearchRequest request) => GetPrimaryEntityMetadata(context, result, request, null, null);

        public string Icon { get; } = Constants.Icon;
        public string Domain { get; } = Constants.Domain;
        public string About { get; } = Constants.About;

        public AuthMethods AuthMethods { get; } = Constants.AuthMethods;
        public IEnumerable<Control> Properties { get; } = Constants.Properties;
        public Guide Guide { get; } = Constants.Guide;
        public IntegrationType Type { get; } = Constants.IntegrationType;
    }
}
