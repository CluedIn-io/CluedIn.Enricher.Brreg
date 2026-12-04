// --------------------------------------------------------------------------------------------------------------------
// <copyright file="BrregTests.cs" company="Clued In">
//   Copyright (c) 2018 Clued In. All rights reserved.
// </copyright>
// <summary>
//   Implements the Brreg tests class.
// </summary>
// --------------------------------------------------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Linq;
using CluedIn.Core;
using CluedIn.Core.Data;
using CluedIn.Core.Data.Parts;
using CluedIn.Core.Messages.Processing;
using CluedIn.ExternalSearch;
using CluedIn.ExternalSearch.Providers.Bregg;
using CluedIn.ExternalSearch.Providers.Bregg.Models;
using CluedIn.ExternalSearch.Providers.Bregg.Vocabularies;
using CluedIn.Testing.Base.ExternalSearch;
using Moq;
using Newtonsoft.Json;
using RestSharp;
using Xunit;
using TestContext = CluedIn.Testing.Base.Context.TestContext;

namespace ExternalSearch.Bregg.Integration.Tests
{
    public class BrregTests : BaseExternalSearchTest<BrregExternalSearchProvider>
    {
        [Fact]
        public void RestResponseContent_DeserializesWithNewtonsoftJson()
        {
            const string content = @"{
                'organisasjonsnummer': '981125096',
                'navn': 'NORDEA AKTUARTJENESTER NORGE AS',
                'organisasjonsform': {
                    'kode': 'AS',
                    'beskrivelse': 'Aksjeselskap'
                },
                '_links': {
                    'self': { 'href': 'https://data.brreg.no/enhetsregisteret/api/enheter/981125096' }
                },
                'registrertIMvaregisteret': true,
                'paategninger': [{
                    'infotype': 'KONT',
                    'tekst': 'Kontaktperson mangler',
                    'innfoertDato': '2024-12-19'
                }],
                'naeringskode1': {
                    'kode': '66.290',
                    'beskrivelse': 'Tjenester tilknyttet forsikringsvirksomhet'
                }
            }";

            var organization = JsonConvert.DeserializeObject<BrregOrganization>(content);

            Assert.Equal(981125096, organization.BrregNumber);
            Assert.Equal("NORDEA AKTUARTJENESTER NORGE AS", organization.Name);
            Assert.Equal("{\"kode\":\"AS\",\"beskrivelse\":\"Aksjeselskap\"}", organization.OrganisationType);
            Assert.Equal("{\"self\":{\"href\":\"https://data.brreg.no/enhetsregisteret/api/enheter/981125096\"}}", organization.Links);
            Assert.True(organization.RegistredImGoodsRegisterBool == true);
            Assert.Equal("66.290", organization.IndustryCode1.Code);
            Assert.Equal("Kontaktperson mangler", organization.Endorsements.Single().Text);
        }

        [Fact]
        public void PopulateMetadata_MapsHistoricalNamesToNumberedProperties()
        {
            const string content = @"{
                'organisasjonsnummer': '923609016',
                'navn': 'EQUINOR ASA',
                'historiskeNavn': [
                    { 'fraDato': '1995-03-12 16:23:00', 'navn': 'Den norske stats oljeselskap a.s', 'tilDato': '2001-05-11 08:32:09' },
                    { 'fraDato': '2001-05-11 08:32:09', 'navn': 'STATOIL ASA',                      'tilDato': '2007-10-01 06:44:33' },
                    { 'fraDato': '2007-10-01 06:44:33', 'navn': 'STATOILHYDRO ASA',                 'tilDato': '2009-11-02 07:56:24' },
                    { 'fraDato': '2009-11-02 07:56:24', 'navn': 'STATOIL ASA',                      'tilDato': '2018-05-16 07:05:45' }
                ]
            }";

            var organization = JsonConvert.DeserializeObject<BrregOrganization>(content);
            var query = new ExternalSearchQuery { ProviderId = Guid.NewGuid(), QueryKey = "923609016", EntityType = EntityType.Organization };
            var result = new ExternalSearchQueryResult<BrregOrganization>(query, organization);

            var request = new Mock<IExternalSearchRequest>();
            request.Setup(r => r.EntityMetaData).Returns(new EntityMetadataPart {
                Name = "Equinor",
                EntityType = EntityType.Organization,
                OriginEntityCode = new EntityCode(EntityType.Organization, "brreg", "923609016")
            });

            var metadata = new EntityMetadataPart();

            new BrregExternalSearchProvider().PopulateMetadata(metadata, result, request.Object, new Dictionary<string, object>());

            var vocabulary = BrregVocabulary.Organization;

            Assert.Equal("Den norske stats oljeselskap a.s", metadata.Properties[vocabulary.HistoricalName[0]]);
            Assert.Equal("1995-03-12 to 2001-05-11",         metadata.Properties[vocabulary.HistoricalNameDate[0]]);
            Assert.Equal("STATOIL ASA",                      metadata.Properties[vocabulary.HistoricalName[1]]);
            Assert.Equal("2001-05-11 to 2007-10-01",         metadata.Properties[vocabulary.HistoricalNameDate[1]]);
            Assert.Equal("STATOILHYDRO ASA",                 metadata.Properties[vocabulary.HistoricalName[2]]);
            Assert.Equal("2007-10-01 to 2009-11-02",         metadata.Properties[vocabulary.HistoricalNameDate[2]]);
            Assert.Equal("STATOIL ASA",                      metadata.Properties[vocabulary.HistoricalName[3]]);
            Assert.Equal("2009-11-02 to 2018-05-16",         metadata.Properties[vocabulary.HistoricalNameDate[3]]);
            Assert.False(metadata.Properties.ContainsKey(vocabulary.HistoricalName[4]));
        }

        [Fact]
        public void Vocabulary_HistoricalNameKeys_HaveSpacedDisplayNames()
        {
            var vocabulary = BrregVocabulary.Organization;

            Assert.Equal("Historical Name 5", vocabulary.HistoricalName[4].DisplayName);
            Assert.Equal("Historical Name 5 Date", vocabulary.HistoricalNameDate[4].DisplayName);
            Assert.Equal("brreg.organization.historicalName5Date", vocabulary.HistoricalNameDate[4].ToString());
        }

        [Fact]
        public void PopulateMetadata_WithoutHistoricalNames_DoesNotAddHistoricalNameProperties()
        {
            var organization = JsonConvert.DeserializeObject<BrregOrganization>("{ 'organisasjonsnummer': '981125096', 'navn': 'NORDEA AKTUARTJENESTER NORGE AS' }");
            var query = new ExternalSearchQuery { ProviderId = Guid.NewGuid(), QueryKey = "981125096", EntityType = EntityType.Organization };
            var result = new ExternalSearchQueryResult<BrregOrganization>(query, organization);

            var request = new Mock<IExternalSearchRequest>();
            request.Setup(r => r.EntityMetaData).Returns(new EntityMetadataPart {
                EntityType = EntityType.Organization,
                OriginEntityCode = new EntityCode(EntityType.Organization, "brreg", "981125096")
            });

            var metadata = new EntityMetadataPart();

            new BrregExternalSearchProvider().PopulateMetadata(metadata, result, request.Object, new Dictionary<string, object>());

            Assert.False(metadata.Properties.ContainsKey(BrregVocabulary.Organization.HistoricalName[0]));
            Assert.False(metadata.Properties.ContainsKey(BrregVocabulary.Organization.HistoricalNameDate[0]));
        }

        [Fact]
        public void PopulateMetadata_WithEmptyHistoricalNames_DoesNotAddHistoricalNameProperties()
        {
            var metadata = PopulateHistoricalNames(new List<HistoricalName>());

            Assert.Empty(HistoricalNameProperties(metadata));
        }

        [Fact]
        public void PopulateMetadata_WithOneHistoricalName_MapsOnlyTheFirstKeys()
        {
            var metadata = PopulateHistoricalNames(new List<HistoricalName> {
                new HistoricalName { Name = "STATOIL ASA", FromDate = "2001-05-11 08:32:09", ToDate = "2007-10-01 06:44:33" }
            });

            var vocabulary = BrregVocabulary.Organization;

            Assert.Equal("STATOIL ASA",              metadata.Properties[vocabulary.HistoricalName[0]]);
            Assert.Equal("2001-05-11 to 2007-10-01", metadata.Properties[vocabulary.HistoricalNameDate[0]]);
            Assert.Equal(2, HistoricalNameProperties(metadata).Count);
        }

        [Theory]
        [InlineData(20, 20)]
        [InlineData(21, 20)]
        [InlineData(25, 20)]
        public void PopulateMetadata_WithManyHistoricalNames_MapsAtMostTwentyInOrder(int returnedByBrreg, int expectedMapped)
        {
            var historicalNames = Enumerable.Range(1, returnedByBrreg)
                .Select(i => new HistoricalName {
                    Name     = $"Name {i}",
                    FromDate = $"{2000 + i}-01-01 10:00:00",
                    ToDate   = $"{2000 + i}-12-31 23:59:59"
                })
                .ToList();

            var metadata = PopulateHistoricalNames(historicalNames);

            var vocabulary = BrregVocabulary.Organization;

            for (var i = 0; i < expectedMapped; i++)
            {
                Assert.Equal($"Name {i + 1}",                                metadata.Properties[vocabulary.HistoricalName[i]]);
                Assert.Equal($"{2001 + i}-01-01 to {2001 + i}-12-31",        metadata.Properties[vocabulary.HistoricalNameDate[i]]);
            }

            Assert.Equal(expectedMapped * 2, HistoricalNameProperties(metadata).Count);
            Assert.False(metadata.Properties.ContainsKey("brreg.organization.historicalName21"));
            Assert.False(metadata.Properties.ContainsKey("brreg.organization.historicalName21Date"));
        }

        [Fact]
        public void PopulateMetadata_WithHistoricalNameWithoutName_SkipsItWithoutLeavingAGap()
        {
            var metadata = PopulateHistoricalNames(new List<HistoricalName> {
                new HistoricalName { Name = "First",  FromDate = "2001-01-01 00:00:00", ToDate = "2002-01-01 00:00:00" },
                new HistoricalName { Name = " ",      FromDate = "2002-01-01 00:00:00", ToDate = "2003-01-01 00:00:00" },
                new HistoricalName { Name = "Second", FromDate = "2003-01-01 00:00:00", ToDate = "2004-01-01 00:00:00" }
            });

            var vocabulary = BrregVocabulary.Organization;

            Assert.Equal("First",  metadata.Properties[vocabulary.HistoricalName[0]]);
            Assert.Equal("Second", metadata.Properties[vocabulary.HistoricalName[1]]);
            Assert.Equal("2003-01-01 to 2004-01-01", metadata.Properties[vocabulary.HistoricalNameDate[1]]);
            Assert.Equal(4, HistoricalNameProperties(metadata).Count);
        }

        [Theory]
        [InlineData("2001-05-11 08:32:09", null,                  "from 2001-05-11")]
        [InlineData(null,                  "2007-10-01 06:44:33", "until 2007-10-01")]
        [InlineData("2001-05-11",          "2007-10-01",          "2001-05-11 to 2007-10-01")]
        public void PopulateMetadata_WithPartialHistoricalNameDates_FormatsAvailableDates(string fromDate, string toDate, string expected)
        {
            var metadata = PopulateHistoricalNames(new List<HistoricalName> {
                new HistoricalName { Name = "STATOIL ASA", FromDate = fromDate, ToDate = toDate }
            });

            Assert.Equal(expected, metadata.Properties[BrregVocabulary.Organization.HistoricalNameDate[0]]);
        }

        [Fact]
        public void PopulateMetadata_WithoutHistoricalNameDates_DoesNotAddTheDateProperty()
        {
            var metadata = PopulateHistoricalNames(new List<HistoricalName> {
                new HistoricalName { Name = "STATOIL ASA" }
            });

            Assert.Equal("STATOIL ASA", metadata.Properties[BrregVocabulary.Organization.HistoricalName[0]]);
            Assert.False(metadata.Properties.ContainsKey(BrregVocabulary.Organization.HistoricalNameDate[0]));
        }

        private static EntityMetadataPart PopulateHistoricalNames(List<HistoricalName> historicalNames)
        {
            var organization = new BrregOrganization { BrregNumber = 923609016, Name = "EQUINOR ASA", HistoricalNames = historicalNames };
            var query = new ExternalSearchQuery { ProviderId = Guid.NewGuid(), QueryKey = "923609016", EntityType = EntityType.Organization };
            var result = new ExternalSearchQueryResult<BrregOrganization>(query, organization);

            var request = new Mock<IExternalSearchRequest>();
            request.Setup(r => r.EntityMetaData).Returns(new EntityMetadataPart {
                Name = "Equinor",
                EntityType = EntityType.Organization,
                OriginEntityCode = new EntityCode(EntityType.Organization, "brreg", "923609016")
            });

            var metadata = new EntityMetadataPart();

            new BrregExternalSearchProvider().PopulateMetadata(metadata, result, request.Object, new Dictionary<string, object>());

            return metadata;
        }

        private static List<string> HistoricalNameProperties(EntityMetadataPart metadata)
        {
            return metadata.Properties.Keys.Where(k => k.Contains("historicalName")).ToList();
        }

        [Fact]
        public void SearchResponse_DeserializesObjectLinks()
        {
            const string content = @"{
                '_embedded': { 'enheter': [] },
                '_links': {
                    'first': { 'href': 'https://data.brreg.no/enhetsregisteret/api/enheter?page=0' },
                    'self': { 'href': 'https://data.brreg.no/enhetsregisteret/api/enheter?page=1' }
                },
                'page': { 'size': 30, 'totalElements': 315, 'totalPages': 11, 'number': 0 }
            }";

            var response = JsonConvert.DeserializeObject<RootBrregOrganization>(content);

            Assert.Equal("https://data.brreg.no/enhetsregisteret/api/enheter?page=0", response.Links["first"].Href);
            Assert.Equal(315, response.Page.TotalElements);
            Assert.Equal(11, response.Page.TotalPages);
            Assert.Equal(0, response.Page.PageNumber);
        }

        [Theory]
        [InlineData("981125096")]
        public void Id_ResultFound(string brregId)
        {
            var properties = new EntityMetadataPart();
            properties.Properties.Add(CluedIn.Core.Data.Vocabularies.Vocabularies.CluedInOrganization.CodesBrreg, brregId);

            IEntityMetadata entityMetadata = new EntityMetadataPart() {
                Name = "Brreg-" + brregId,
                EntityType = EntityType.Organization,
                OriginEntityCode = new EntityCode(EntityType.Organization, "brreg", brregId),
                Properties = properties.Properties
            };

            Setup(null, entityMetadata);

            testContext.ProcessingHub.Verify(h => h.SendCommandAsync(It.IsAny<ProcessClueCommand>()), Times.AtLeastOnce);

            Assert.NotEmpty(clues);
        }

        [Theory]
        [InlineData("971227222")]
        public void Id_HasWebsite(string brregId)
        {
            var properties = new EntityMetadataPart();
            properties.Properties.Add(CluedIn.Core.Data.Vocabularies.Vocabularies.CluedInOrganization.CodesBrreg, brregId);

            IEntityMetadata entityMetadata = new EntityMetadataPart() {
                Name = "Brreg-" + brregId,
                EntityType = EntityType.Organization,
                OriginEntityCode = new EntityCode(EntityType.Organization, "brreg", brregId),
                Properties = properties.Properties
            };

            Setup(null, entityMetadata);

            testContext.ProcessingHub.Verify(h => h.SendCommandAsync(It.IsAny<ProcessClueCommand>()), Times.AtLeastOnce);

            Assert.NotEmpty(clues);
            var clue = clues.First().Decompress();

            Assert.True(clue.Details.Data.EntityData.Properties.ContainsKey(BrregVocabulary.Organization.Website));
        }

        [Theory]
        [InlineData("123456789")]
        public void Id_NotResultFound(string brregId)
        {
            var properties = new EntityMetadataPart();
            properties.Properties.Add(CluedIn.Core.Data.Vocabularies.Vocabularies.CluedInOrganization.CodesBrreg, brregId);

            IEntityMetadata entityMetadata = new EntityMetadataPart() {
                EntityType = EntityType.Organization,
                Properties = properties.Properties
            };

            Setup(null, entityMetadata);

            testContext.ProcessingHub.Verify(h => h.SendCommandAsync(It.IsAny<ProcessClueCommand>()), Times.Never);
            Assert.Empty(clues);
        }

        [Theory]
        [InlineData("NETTO AS", "NO")]
        public void TestResultsFound(string name, string countryCode)
        {
            var properties = new EntityMetadataPart();
            properties.Properties.Add(CluedIn.Core.Data.Vocabularies.Vocabularies.CluedInOrganization.OrganizationName, name);
            properties.Properties.Add(CluedIn.Core.Data.Vocabularies.Vocabularies.CluedInOrganization.AddressCountryCode,
                countryCode);

            IEntityMetadata entityMetadata = new EntityMetadataPart() {
                Name             = name,
                EntityType       = EntityType.Organization,
                OriginEntityCode = new EntityCode(EntityType.Organization, "test", name),
                Properties       = properties.Properties
            };

            Setup(null, entityMetadata);

            testContext.ProcessingHub.Verify(h => h.SendCommandAsync(It.IsAny<ProcessClueCommand>()), Times.AtLeastOnce);

            Assert.NotEmpty(clues);
        }

        [Theory]
        [InlineData("NETTO AS")]
        public void NameOnly_ResultsFound(string name)
        {
            var properties = new EntityMetadataPart();
            properties.Properties.Add(CluedIn.Core.Data.Vocabularies.Vocabularies.CluedInOrganization.OrganizationName, name);

            IEntityMetadata entityMetadata = new EntityMetadataPart() {
                                                                          Name             = name,
                                                                          EntityType       = EntityType.Organization,
                                                                          OriginEntityCode = new EntityCode(EntityType.Organization, "test", name),
                                                                          Properties       = properties.Properties
                                                                      };

            Setup(null, entityMetadata);

            testContext.ProcessingHub.Verify(h => h.SendCommandAsync(It.IsAny<ProcessClueCommand>()), Times.AtLeastOnce);

            Assert.NotEmpty(clues);
        }

        [Theory]
        [InlineData("NETTO", "http://netto.no")]
        public void WebsiteTldResultsFound(string name, string website)
        {
            var properties = new EntityMetadataPart();
            properties.Properties.Add(CluedIn.Core.Data.Vocabularies.Vocabularies.CluedInOrganization.OrganizationName, name);
            properties.Properties.Add(CluedIn.Core.Data.Vocabularies.Vocabularies.CluedInOrganization.Website, website);

            IEntityMetadata entityMetadata = new EntityMetadataPart() {
                                                                          Name             = name,
                                                                          EntityType       = EntityType.Organization,
                                                                          OriginEntityCode = new EntityCode(EntityType.Organization, "test", name),
                                                                          Properties       = properties.Properties
                                                                      };

            Setup(null, entityMetadata);

            testContext.ProcessingHub.Verify(h => h.SendCommandAsync(It.IsAny<ProcessClueCommand>()), Times.AtLeastOnce);

            Assert.NotEmpty(clues);
        }

        [Theory]
        [InlineData("NETTO", "http://netto.com")]
        public void WebsiteTldNoResultsFound(string name, string website)
        {
            var properties = new EntityMetadataPart();
            properties.Properties.Add(CluedIn.Core.Data.Vocabularies.Vocabularies.CluedInOrganization.OrganizationName, name);
            properties.Properties.Add(CluedIn.Core.Data.Vocabularies.Vocabularies.CluedInOrganization.Website, website);

            IEntityMetadata entityMetadata = new EntityMetadataPart() {
                                                                          Name       = name,
                                                                          EntityType = EntityType.Organization,
                                                                          Properties = properties.Properties
                                                                      };

            Setup(null, entityMetadata);

            testContext.ProcessingHub.Verify(h => h.SendCommandAsync(It.IsAny<ProcessClueCommand>()), Times.Never);
            Assert.Empty(clues);
        }

        [Theory]
        [InlineData("NETTO")]
        public void TestMultipleMatchingResultsFound(string name)
        {
            var properties = new EntityMetadataPart();
            properties.Properties.Add(CluedIn.Core.Data.Vocabularies.Vocabularies.CluedInOrganization.OrganizationName, name);
            properties.Properties.Add(CluedIn.Core.Data.Vocabularies.Vocabularies.CluedInOrganization.AddressCountryCode, "NO");

            IEntityMetadata entityMetadata = new EntityMetadataPart() {
                Name             = name,
                EntityType       = EntityType.Organization,
                OriginEntityCode = new EntityCode(EntityType.Organization, "test", name),
                Properties       = properties.Properties
            };

            Setup(null, entityMetadata);

            testContext.ProcessingHub.Verify(h => h.SendCommandAsync(It.IsAny<ProcessClueCommand>()), Times.AtLeastOnce);

            Assert.NotEmpty(clues);
        }

        [Theory]
        [InlineData("Harry Sacks Holdings IVS")]
        public void TestNoResultsFound(string name)
        {
            var properties = new EntityMetadataPart();
            properties.Properties.Add(CluedIn.Core.Data.Vocabularies.Vocabularies.CluedInOrganization.OrganizationName, name);

            IEntityMetadata entityMetadata = new EntityMetadataPart() {
                Name       = name,
                EntityType = EntityType.Organization,
                Properties = properties.Properties
            };

            Setup(null, entityMetadata);

            testContext.ProcessingHub.Verify(h => h.SendCommandAsync(It.IsAny<ProcessClueCommand>()), Times.Never);

            Assert.Empty(clues);
        }

        [Theory]
        [InlineData("NETTO")]
        public void TestNoCountryCode(string name)
        {
            var properties = new EntityMetadataPart();
            properties.Properties.Add(CluedIn.Core.Data.Vocabularies.Vocabularies.CluedInOrganization.OrganizationName, name);

            IEntityMetadata entityMetadata = new EntityMetadataPart() {
                Name       = name,
                EntityType = EntityType.Organization,
                Properties = properties.Properties
            };

            Setup(null, entityMetadata);

            testContext.ProcessingHub.Verify(h => h.SendCommandAsync(It.IsAny<ProcessClueCommand>()), Times.Never);

            Assert.True(clues.Count == 0);
        }

        [Theory]
        [InlineData("NETTO AS", "AF")]
        [Trait("Category", "slow")]
        public void TestWrongCountryCode(string name, string countryCode)
        {
            var properties = new EntityMetadataPart();
            properties.Properties.Add(CluedIn.Core.Data.Vocabularies.Vocabularies.CluedInOrganization.AddressCountryCode,
                countryCode);
            properties.Properties.Add(CluedIn.Core.Data.Vocabularies.Vocabularies.CluedInOrganization.OrganizationName, name);

            IEntityMetadata entityMetadata = new EntityMetadataPart() {
                Name       = name,
                EntityType = EntityType.Organization,
                Properties = properties.Properties
            };

            Setup(null, entityMetadata);

            testContext.ProcessingHub.Verify(h => h.SendCommandAsync(It.IsAny<ProcessClueCommand>()), Times.Never);

            Assert.Empty(clues);
        }

        [Fact]
        public void HandleEmptyResponseTest()
        {
            var brregExternalSearchProvider = new BrregExternalSearchProvider();

            var brregOrganization = new BrregOrganization {
                BrregNumber = 0,
                Bankrupt = null,
                BusinessAddress = null,
                Name = null
            };

            var orgRoot = new RootBrregOrganization() {
                Embedded = new Unit() { Data = new List<BrregOrganization>() { brregOrganization } },
            };

            var query = new ExternalSearchQuery {
                ProviderId = new Guid("fb23a770-5d9e-4763-91a7-2d81c3c5bcb9"),
                QueryKey = "abc",
                EntityType = EntityType.Organization
            };

            var result = new ExternalSearchQueryResult<BrregOrganization>(query, brregOrganization);
            var dummyContext = new TestContext().Context;
            var dummyRequest = new DummyRequest();

            var clues = brregExternalSearchProvider.BuildClues(dummyContext, query, result, dummyRequest);

            Assert.True(clues == null);
        }

        [Theory]
        [InlineData("981125096")]
        public void Id_DeserializationTest(string brregId)
        {
            var client  = new RestClient("https://data.brreg.no/enhetsregisteret");
#if CLUEDIN_V50
            var request = new RestRequest($"api/enheter/{brregId}", Method.Get);
#else
            var request = new RestRequest($"api/enheter/{brregId}", Method.GET);
#endif

            var response = client.Execute(request);
            var organization = JsonConvert.DeserializeObject<BrregOrganization>(response.Content);

            Assert.IsType<BrregOrganization>(organization);
            Assert.NotNull(organization.OrganisationType);
            Assert.True(BrregExternalSearchProviderUtil.IsJson(organization.OrganisationType));
            Assert.True(BrregExternalSearchProviderUtil.IsJson(organization.Links));

            var fullValue = JsonConvert.DeserializeObject<OrganizationType>(organization.OrganisationType);
            Assert.IsType<OrganizationType>(fullValue);
            Assert.NotNull(fullValue.Links.Self.Href);

            var selfLink = JsonConvert.DeserializeObject<SelfLink>(organization.Links);
            Assert.NotNull(selfLink.Self.Href);
        }

        [Theory]
        [InlineData("barclays")]
        public void Name_DeserializationTest(string name)
        {
            var client = new RestClient("https://data.brreg.no/enhetsregisteret");
#if CLUEDIN_V50
            var request = new RestRequest($"api/enheter?page=0&size=30&navn={name}", Method.Get);
#else
            var request = new RestRequest($"api/enheter?page=0&size=30&navn={name}", Method.GET);
#endif

            var response = client.Execute(request);
            var root = JsonConvert.DeserializeObject<RootBrregOrganization>(response.Content);
            var barclayOffshoreServices = root.Embedded.Data.Single(e => e.BrregNumber == 924315563);

            Assert.Equal("Kontaktperson mangler. Virksomheten har fått pålegg om å melde manglende rolle", barclayOffshoreServices.Endorsements.Single().Text);
        }
    }
}
