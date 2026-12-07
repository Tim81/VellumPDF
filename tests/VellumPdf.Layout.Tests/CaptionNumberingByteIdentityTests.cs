// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Elements;
using static VellumPdf.Layout.Tests.PreformattedSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// A document that does not set <see cref="Document.CaptionNumbering"/> writes the bytes it wrote
/// before captions could be numbered (#301), and one that sets it writes the same bytes unless a
/// placement of its is counted. The documents are <see cref="CaptionR1Population"/>: each valid pair
/// of element and caption position in each context, under each claim, with and without heading
/// numbering, at two alignments and with a caption of one line and of several. A cell of the
/// population is recorded below as the SHA-256 of the results of its eight variants, taken from the
/// build before the numbering was added; a document that is refused records the exception type and
/// a hash of its message, so a changed refusal is a change too.
/// </summary>
public sealed class CaptionNumberingByteIdentityTests
{
    private static readonly Dictionary<string, string> Recorded = new(StringComparer.Ordinal)
    {
        ["img-flow|None"] = "9429077CF81ADD22296D9361F36EDCEB3C2E4629D3980D9FC19F0F26900BFB4B",
        ["img-flow|PdfA2b"] = "7B05443EBD5B3EFAFEB8D655E3A00DF617991BF7ABD3C5A76A30B67B883805F6",
        ["img-flow|PdfA2u"] = "9D5B208126EAD8953CB35E8F095DDC0AFBB5E43D40FA68D54ECF02E59E964AD1",
        ["img-flow|PdfA2a"] = "B5805E062D102110D0CC220B4306897CD09ED83A79C898CD15C42CC8880CA4EC",
        ["img-flow|PdfUA1"] = "102422344D0091068F2212E5ABAF32D4E0C23E54383F079DCCC9A4A512D46D99",
        ["tbl-before-flow|None"] = "A3969D62CB91C2FBCB1A435724AEA9D253DB45EDBBEB5DCB242EAA8D1D72BC05",
        ["tbl-before-flow|PdfA2b"] = "9EA7298E3BB050F4C3975BF87637F385333D71C032C51AD3F061C71D570468EB",
        ["tbl-before-flow|PdfA2u"] = "E634FD8935704C7DA212F0CE2113C6ECB7FE04431BE2DACB1648FA92938A4AA0",
        ["tbl-before-flow|PdfA2a"] = "2282FADCB703AD1C251C4349E98BEA93CD240C7143CBDB77FBB5CB7F8BCE35E5",
        ["tbl-before-flow|PdfUA1"] = "F20EB96393BF1431F75C2C0B8A7480802003DB2636B20DC77AD4F192ED40D3C3",
        ["tbl-after-flow|None"] = "11EF4266688A5D0569D13E0C57039E9061B87C3DAA8103301A854B0CDC1C3EC6",
        ["tbl-after-flow|PdfA2b"] = "FED28CB1263E5F1A9D4A736FB5342A34713CE720BAD78A340E7C082E71018001",
        ["tbl-after-flow|PdfA2u"] = "151A506F99382922188DB23392057F9B5F325016789EA39F32C1D8D08408B454",
        ["tbl-after-flow|PdfA2a"] = "4C607BA1849E90433819C223C1E4DD500AEB0940C799DEB67BD4225C4DA4B951",
        ["tbl-after-flow|PdfUA1"] = "3012C52BEA9406B788288A552CC4773CBEC0C1E556C5C41A78E5BBE91D4C6294",
        ["list-before-flow|None"] = "7A53D6A2687DC9393177A2A3832B6D9893B99BB0B8E75ED2F266C7A5757FD73B",
        ["list-before-flow|PdfA2b"] = "2F1D1470C53FD6037B5328538636FAF5F397CBA6E2FECAD859EC743DC403F060",
        ["list-before-flow|PdfA2u"] = "340E46E816B931DC930CCA1CF148A42BEB397BC2A490E2BBFA2323BCBE48419C",
        ["list-before-flow|PdfA2a"] = "3AD7AB5592D97C5404DCB183E00D5DEFB50D623E5779A8B65A5B2F6B869FF2C6",
        ["list-before-flow|PdfUA1"] = "622BBFD23F26896F4DCC76DE1A31F52A71818A75539418DC86AEA516C7663965",
        ["list-no-items|None"] = "5E19FB390B4B59801551B8633DB5833D1BD9F2CBD0488DF208ED78DD214A18AA",
        ["list-no-items|PdfA2b"] = "41321DAEAC38E694E12C3D495F54041A2C209F1BF5AEAB5840985D6D838E543E",
        ["list-no-items|PdfA2u"] = "8E7AC1A7817D6FC602BC21815129655D95978C0C7B58021830DBD62A4E3FEA80",
        ["list-no-items|PdfA2a"] = "BB56EA29B9384B4BDFCD0DE78AB851357FBB7B2D8E6E93B357AF6F5C4E2B8C2E",
        ["list-no-items|PdfUA1"] = "988B1B2D7773036E0F419FA11333F4479F71A14D68EB3B410D76E268641DF087",
        ["tbl-before-split|None"] = "9E0459AF440012C05968A392A1C50F98ACBDC0FF24A2637430625DC6F4A84BDE",
        ["tbl-before-split|PdfA2b"] = "02C1478A6E73AB1AA18D89F7B8941D3AA55C3B073E7BEF0E6F8DC878AD8DB12C",
        ["tbl-before-split|PdfA2u"] = "F54BE0739F7354D20A08B4F048B84D6C565EFD829318796CE01D1D663E2452CC",
        ["tbl-before-split|PdfA2a"] = "39D296C271215A72029B69EFB165488CF2CAF6817F157B0E39271B355B43D275",
        ["tbl-before-split|PdfUA1"] = "DB08B3FBB8C81FB5E1C92B8EB49CA0C9BB0CB88681CD03B7558646FC863AFBA8",
        ["tbl-after-split|None"] = "182EA158DD2D1309D1E117BF3DD52B331DB663FB706140F30E2525F9924BD678",
        ["tbl-after-split|PdfA2b"] = "F0991F85672D8484A5308E847297BFD4F0E7C8D3B3DE8A260DCC459259FAF979",
        ["tbl-after-split|PdfA2u"] = "E231A93DF412E0B5BA85CDE801DA40A3A710C6483D5E81088F271386339025E7",
        ["tbl-after-split|PdfA2a"] = "FAA00EA769F60D7B9AFC370B3F25423EC8F2B877A972E60D59EC2A791D24C996",
        ["tbl-after-split|PdfUA1"] = "A2960630E4A7096CC18204FCF23D608A8C43C7BCF102D42D1FD1D2D908D70F7C",
        ["list-split|None"] = "68DC2A0A09D771B56EE350C7260CC562FBF8FB6E00467612E300B98148EB120B",
        ["list-split|PdfA2b"] = "587514CA7B895BA61760DB28E74E3A2B6105DEE31FC900A39A3E6FD553DBA5BE",
        ["list-split|PdfA2u"] = "E1CCC23FB28E8FB9A26F04B046DFF97BE4CCD0B7DE7BB060839B389C38837E38",
        ["list-split|PdfA2a"] = "1DC6771C2C173A749644626ECC27E3F12809CAD16A3598CBA324709B10BBF883",
        ["list-split|PdfUA1"] = "EDBEE60F34536878E6E5777AEF338AB632BFCC73C2993425421D645F78F68D77",
        ["img-in-block|None"] = "A257F17D417E672A8453542FA2E63AD998D8AD7847FA19E552393F3200C61BCF",
        ["img-in-block|PdfA2b"] = "A514A60BABF13222C4F60AE0B94575BBAE88F44FDEAE16830EA1CFCBC06A49EA",
        ["img-in-block|PdfA2u"] = "224B296141BE42E212DC62318C4FCA889702628F1654BCC3A0FF902D492813A2",
        ["img-in-block|PdfA2a"] = "4A027FF1771E0562C7D4763239EBBCE7B96B23ACAEA980F739B50B2F6448889E",
        ["img-in-block|PdfUA1"] = "A242DCF7233AB4FBD80D46AAC4B34CE3B739F0C56F0363D5D3367DF00503D1D5",
        ["img-in-artifact-block|None"] = "69E2DFF24159F676A9F30917D42BC1278B6A82BEE8F9305C302D1D1CA4F58AEB",
        ["img-in-artifact-block|PdfA2b"] = "A514A60BABF13222C4F60AE0B94575BBAE88F44FDEAE16830EA1CFCBC06A49EA",
        ["img-in-artifact-block|PdfA2u"] = "224B296141BE42E212DC62318C4FCA889702628F1654BCC3A0FF902D492813A2",
        ["img-in-artifact-block|PdfA2a"] = "7C58BA9938FB833984299905BE1462FE6A645CEB1EF23F60955EBE406B09BE7A",
        ["img-in-artifact-block|PdfUA1"] = "B383755E002C006471EFFAECC8B09FC35741651140C0DF55DBB357480BD24EEE",
        ["tbl-before-renderer|None"] = "A3969D62CB91C2FBCB1A435724AEA9D253DB45EDBBEB5DCB242EAA8D1D72BC05",
        ["tbl-before-renderer|PdfA2b"] = "9EA7298E3BB050F4C3975BF87637F385333D71C032C51AD3F061C71D570468EB",
        ["tbl-before-renderer|PdfA2u"] = "E634FD8935704C7DA212F0CE2113C6ECB7FE04431BE2DACB1648FA92938A4AA0",
        ["tbl-before-renderer|PdfA2a"] = "2282FADCB703AD1C251C4349E98BEA93CD240C7143CBDB77FBB5CB7F8BCE35E5",
        ["tbl-before-renderer|PdfUA1"] = "F20EB96393BF1431F75C2C0B8A7480802003DB2636B20DC77AD4F192ED40D3C3",
        ["tbl-after-renderer|None"] = "11EF4266688A5D0569D13E0C57039E9061B87C3DAA8103301A854B0CDC1C3EC6",
        ["tbl-after-renderer|PdfA2b"] = "FED28CB1263E5F1A9D4A736FB5342A34713CE720BAD78A340E7C082E71018001",
        ["tbl-after-renderer|PdfA2u"] = "151A506F99382922188DB23392057F9B5F325016789EA39F32C1D8D08408B454",
        ["tbl-after-renderer|PdfA2a"] = "4C607BA1849E90433819C223C1E4DD500AEB0940C799DEB67BD4225C4DA4B951",
        ["tbl-after-renderer|PdfUA1"] = "3012C52BEA9406B788288A552CC4773CBEC0C1E556C5C41A78E5BBE91D4C6294",
        ["list-renderer|None"] = "7A53D6A2687DC9393177A2A3832B6D9893B99BB0B8E75ED2F266C7A5757FD73B",
        ["list-renderer|PdfA2b"] = "2F1D1470C53FD6037B5328538636FAF5F397CBA6E2FECAD859EC743DC403F060",
        ["list-renderer|PdfA2u"] = "340E46E816B931DC930CCA1CF148A42BEB397BC2A490E2BBFA2323BCBE48419C",
        ["list-renderer|PdfA2a"] = "3AD7AB5592D97C5404DCB183E00D5DEFB50D623E5779A8B65A5B2F6B869FF2C6",
        ["list-renderer|PdfUA1"] = "622BBFD23F26896F4DCC76DE1A31F52A71818A75539418DC86AEA516C7663965",
        ["img-renderer|None"] = "9429077CF81ADD22296D9361F36EDCEB3C2E4629D3980D9FC19F0F26900BFB4B",
        ["img-renderer|PdfA2b"] = "7B05443EBD5B3EFAFEB8D655E3A00DF617991BF7ABD3C5A76A30B67B883805F6",
        ["img-renderer|PdfA2u"] = "9D5B208126EAD8953CB35E8F095DDC0AFBB5E43D40FA68D54ECF02E59E964AD1",
        ["img-renderer|PdfA2a"] = "B5805E062D102110D0CC220B4306897CD09ED83A79C898CD15C42CC8880CA4EC",
        ["img-renderer|PdfUA1"] = "102422344D0091068F2212E5ABAF32D4E0C23E54383F079DCCC9A4A512D46D99",
        ["tbl-before-start2|None"] = "4F60C1496A3E7803F22D7B3A1953350501DA252794E541D1DFAF30CEBC90EAB4",
        ["tbl-before-start2|PdfA2b"] = "4DB3DE9A2E66ADCE2CC71BC0D2A9998AF36C46D375D65503F57B2ED97DF09CF9",
        ["tbl-before-start2|PdfA2u"] = "5944FF02E9540BA212A76601D1E276265C3066DC957AE690D268227C63434D49",
        ["tbl-before-start2|PdfA2a"] = "419FB5D276C4F37F52239D17B1878F3E4A63465ECA8745DCA389B420B55E82AD",
        ["tbl-before-start2|PdfUA1"] = "F7E3EC2DEAC0C704C027B955C4B7BA0113EA6BF6F51D055C9B306F543792A233",
        ["tbl-after-start2|None"] = "D3C8DE155661914BAE4E5F2C293C42BEF8A9293DDF87C01028540C51463ADE99",
        ["tbl-after-start2|PdfA2b"] = "B5447756EA12ACCBAF779A7E34218B66779FBE4F45B9A3950CBDE96DB5C1E4D7",
        ["tbl-after-start2|PdfA2u"] = "FCF51350D4E6D8EC08E60A13D6E6EEEA411C34E535901CDD4F074613FBB732ED",
        ["tbl-after-start2|PdfA2a"] = "7C041F885B5205A740C8764B06732BB8BF8B220E54EA142A871B166685F5A182",
        ["tbl-after-start2|PdfUA1"] = "60CAE8C46F6D57E3A7072A45B0E0D0CCC911F2FCAECA85A6395C584C925E456F",
        ["list-start2|None"] = "B574628EC761AF59B8ACEC209D6C1C1281B0799CDDC65D81FF50646AA9567B92",
        ["list-start2|PdfA2b"] = "567D21A04476F9FB2A97274757D2358E5D7A1DD5B02611E277729D76B6FD5C9E",
        ["list-start2|PdfA2u"] = "C6374865476F464CD980DC1C6308CF25B9058AD6EC8DF4471A512C42FECB9617",
        ["list-start2|PdfA2a"] = "139519014F1716FACF3D5E38584900F0283C879AB3222F3E8F0230BEE8B9CF8F",
        ["list-start2|PdfUA1"] = "B4B6F301A7DBB1B6A90C01A215F2EE63394F859B11B88B20D4FF79346EE1AB88",
        ["tbl-before-handsplit|None"] = "9D8454D6869523F376D2EF228BC870C6846B811512AA929390DED758639F651E",
        ["tbl-before-handsplit|PdfA2b"] = "4DBAC70F754A5EE66A3D1D6C574DB344292E6C4C57CD7DBD5FA7593F0F25E137",
        ["tbl-before-handsplit|PdfA2u"] = "A680B1960943939587F07B15902DDFC943C5BEE106A74A0DAC910EEDA4543839",
        ["tbl-before-handsplit|PdfA2a"] = "A4F1B8F6FFB7BC57C2DD3659F74AFD97EE1A571AD6631D941FC586E0B2F9BDF4",
        ["tbl-before-handsplit|PdfUA1"] = "D5ED725650209701239BA649FB701287A79F34D6AF108FC7DC3D09BC0DFF2BC9",
        ["tbl-after-handsplit|None"] = "A768D6A43D5658DCB6C5C87F9F7B95438607711F37A34D9715E175C8D61467FF",
        ["tbl-after-handsplit|PdfA2b"] = "EBFA95B3C261CF39D146C8778BF69F6BA30F48D7848A8E89FF4BD12301BB5032",
        ["tbl-after-handsplit|PdfA2u"] = "4569990CB08048439DC78E6B1180396233F59D16D3A0218111DCD1EB4FA34648",
        ["tbl-after-handsplit|PdfA2a"] = "E56348D048561206ED3CEA39CCFF38E8D278DCAC4CDD1F1D4BA547B09CC22511",
        ["tbl-after-handsplit|PdfUA1"] = "C7CB91A0839AB712496F3025C9B6CC5CBC9EB11C3B42408C9AC271F35BFA9C07",
        ["list-handsplit|None"] = "5FB342B43CAA7AF3B126688B0BFDFA7401269F182E2D6540E5EF09F5080786FA",
        ["list-handsplit|PdfA2b"] = "100CD85E23DF456DC89761767AE76E8C8779D190C1AD3BB80FED88ECFC116605",
        ["list-handsplit|PdfA2u"] = "B9EB9C7CFA78ECDA8AECD59D2EAE2ECA6F06C1212353163D08C6D47D26678B91",
        ["list-handsplit|PdfA2a"] = "BEBCA99F182E261A7F253188D6B3BE65AB12BC955591E2B787EACA2C07B1D9E9",
        ["list-handsplit|PdfUA1"] = "939BD1F467952FBD18A6430340592A11568226A1C0B24DA4ED8DF90F508DCEA8",
        ["img-null-style|None"] = "9429077CF81ADD22296D9361F36EDCEB3C2E4629D3980D9FC19F0F26900BFB4B",
        ["img-null-style|PdfA2b"] = "7B05443EBD5B3EFAFEB8D655E3A00DF617991BF7ABD3C5A76A30B67B883805F6",
        ["img-null-style|PdfA2u"] = "9D5B208126EAD8953CB35E8F095DDC0AFBB5E43D40FA68D54ECF02E59E964AD1",
        ["img-null-style|PdfA2a"] = "B5805E062D102110D0CC220B4306897CD09ED83A79C898CD15C42CC8880CA4EC",
        ["img-null-style|PdfUA1"] = "102422344D0091068F2212E5ABAF32D4E0C23E54383F079DCCC9A4A512D46D99",
        ["tbl-null-style|None"] = "A3969D62CB91C2FBCB1A435724AEA9D253DB45EDBBEB5DCB242EAA8D1D72BC05",
        ["tbl-null-style|PdfA2b"] = "9EA7298E3BB050F4C3975BF87637F385333D71C032C51AD3F061C71D570468EB",
        ["tbl-null-style|PdfA2u"] = "E634FD8935704C7DA212F0CE2113C6ECB7FE04431BE2DACB1648FA92938A4AA0",
        ["tbl-null-style|PdfA2a"] = "2282FADCB703AD1C251C4349E98BEA93CD240C7143CBDB77FBB5CB7F8BCE35E5",
        ["tbl-null-style|PdfUA1"] = "F20EB96393BF1431F75C2C0B8A7480802003DB2636B20DC77AD4F192ED40D3C3",
        ["list-null-style|None"] = "7A53D6A2687DC9393177A2A3832B6D9893B99BB0B8E75ED2F266C7A5757FD73B",
        ["list-null-style|PdfA2b"] = "2F1D1470C53FD6037B5328538636FAF5F397CBA6E2FECAD859EC743DC403F060",
        ["list-null-style|PdfA2u"] = "340E46E816B931DC930CCA1CF148A42BEB397BC2A490E2BBFA2323BCBE48419C",
        ["list-null-style|PdfA2a"] = "3AD7AB5592D97C5404DCB183E00D5DEFB50D623E5779A8B65A5B2F6B869FF2C6",
        ["list-null-style|PdfUA1"] = "622BBFD23F26896F4DCC76DE1A31F52A71818A75539418DC86AEA516C7663965",
        ["artifact-block-twice|None"] = "61986F475692F2F2145B317DB6B57621D47C8E23D830E43458DF14BE59EC79C6",
        ["artifact-block-twice|PdfA2b"] = "FE2012F6EA992EE96541490CCB5F906B4FEEBBDFCC6CF961EE8AE5F63EAE8046",
        ["artifact-block-twice|PdfA2u"] = "3B5608F1A24F1004457365C75573B93BC2CC4F420EA1B35096111F186788A2BB",
        ["artifact-block-twice|PdfA2a"] = "B981CADD2C53885065190C75BEB966572534D2D2BA1675C801607C99E19C2797",
        ["artifact-block-twice|PdfUA1"] = "75F148D4A24BB9CDE5F018615B827AFC4CCC15BB1F483936D1252C7A10818D39",
        ["tbl-twice|None"] = "9C698013AC1CD7086B27C4799F39C8469ACFD0D0C5485307AE3F7FBEAE226B87",
        ["tbl-twice|PdfA2b"] = "6F258EF43CCF5678863D0C19801F9A2114D482F0D2DFF38071405E3E94051C01",
        ["tbl-twice|PdfA2u"] = "A66885C7A7BCCCA7448516E6068568CC8BC995BF01E6EECC3B8AEAD8D5AB754B",
        ["tbl-twice|PdfA2a"] = "42717C0FC0D625F972876C24FE4DAEE8BC9E0AE190C49F2B51D1E78F01CC7FC2",
        ["tbl-twice|PdfUA1"] = "F33B2DDB10B5348C9527D7F8E64D92516C06FEC5C9D30546C78DF15FF20BF411",
        ["img-twice|None"] = "770AFEE5209A5BBCFCB49A4A49BFE7AA932A368F40344C85BB839224A4E59F89",
        ["img-twice|PdfA2b"] = "DFB509AA5BDB9D567F9211E7271082C4564085288DC4D773ED93CF777BEB61FD",
        ["img-twice|PdfA2u"] = "2256AE835551A68A903F08403D1E9077BA6CBFC64F7B2F29C25FC46B354213EE",
        ["img-twice|PdfA2a"] = "638402096793A714963E059AF8BAE05A3923C19150F4CE33FDCC626772D84686",
        ["img-twice|PdfUA1"] = "DAC369AEE066795BC0CD6300F14FED64F144DE5377816DCA9F1FDB7B4B9D16D4",
        ["one-caption-image-and-table|None"] = "512A5BA31DFC903D84AB2477C4387D2F350BB759B89E0FEB45226E84FAF71F37",
        ["one-caption-image-and-table|PdfA2b"] = "432E218E64A566C88007F0413606DD3D02D7AA979F6B619501064D06C8B16C1E",
        ["one-caption-image-and-table|PdfA2u"] = "CE43BFDF621984BC72BCD25558E51BBC9CA137998428DF10117C791237854006",
        ["one-caption-image-and-table|PdfA2a"] = "0F6F22885CFF8989A1F69665027F27D9C46F73F5B1A093DB7851E0594CA2D9B0",
        ["one-caption-image-and-table|PdfUA1"] = "DAC89A2A66041B8768DCD131B2CA847D5F0DAF643CBAB3A93AB5D408805F9C4F",
        ["one-caption-two-tables|None"] = "9C698013AC1CD7086B27C4799F39C8469ACFD0D0C5485307AE3F7FBEAE226B87",
        ["one-caption-two-tables|PdfA2b"] = "6F258EF43CCF5678863D0C19801F9A2114D482F0D2DFF38071405E3E94051C01",
        ["one-caption-two-tables|PdfA2u"] = "A66885C7A7BCCCA7448516E6068568CC8BC995BF01E6EECC3B8AEAD8D5AB754B",
        ["one-caption-two-tables|PdfA2a"] = "42717C0FC0D625F972876C24FE4DAEE8BC9E0AE190C49F2B51D1E78F01CC7FC2",
        ["one-caption-two-tables|PdfUA1"] = "F33B2DDB10B5348C9527D7F8E64D92516C06FEC5C9D30546C78DF15FF20BF411",
        ["img-flow-and-artifact-block|None"] = "7EA72C2258BC2917BF61F9E955CB4D5E9B5AA7203D384D99D14DCDAF777605B7",
        ["img-flow-and-artifact-block|PdfA2b"] = "08D840235F348E5A6A23DFCB8B1FE727424C26026704215F9E2ABDF5F1EF2966",
        ["img-flow-and-artifact-block|PdfA2u"] = "BA7A19E829C29C7E2703C5B8135AA12AD4FA011C6328F59E482E08ED0C1EEE9C",
        ["img-flow-and-artifact-block|PdfA2a"] = "4936A910810A0A3BAE91AA157D6D9CCDC8E0FCF3EF2095DB210FCD28493B5A4A",
        ["img-flow-and-artifact-block|PdfUA1"] = "1445E9FBD91F3C3543EA070F64D00B26FA0C72EF9E062A20639C2CA26B1E4314",
        ["caption-run-anchor|None"] = "428CD849A0D6E302FE7F6ABFF4341C34AC44CAEC1415E6ABEC9E3F3EB1D3802C",
        ["caption-run-anchor|PdfA2b"] = "46AC99C6B8F7139541EB5D27E94B9B6EA3732847FA5CF1BADD6C3A3633FDB487",
        ["caption-run-anchor|PdfA2u"] = "5ED49C66F4DB0E344E44307ABA259D0E7AE41FF6C7E020097560B754D92F412D",
        ["caption-run-anchor|PdfA2a"] = "777F81A866596B70CF6E6479CA9ED2B3A5C5E7CA50889B48A61A1B96513C87A2",
        ["caption-run-anchor|PdfUA1"] = "18AF236F8023FE1DB9B8AFFDDF44792379ED82049675BD51A544E827307FE0AD",
        ["caption-page-reference|None"] = "E71D9B92CB7188F670C88D6ACA862C8E281317B29B1B32ECCD3B355C4D62FB79",
        ["caption-page-reference|PdfA2b"] = "6295858174E92D3B315B3AC8F129748CBD08A55ACCA37CA1DF4F14D1A0720575",
        ["caption-page-reference|PdfA2u"] = "73967BF55A7DF1999475A1DE93B072F9B7F9C53AFAE048F3C40B71B1BB6648D4",
        ["caption-page-reference|PdfA2a"] = "EB25A3B98CB347F3823AFA314398B91E2CC796D8F33C139B547EC69678FA1450",
        ["caption-page-reference|PdfUA1"] = "C2C464C02CE267119E5A589DDBF0007778CED2C632099B79B3CFCCE30B90F71B",
        ["caption-heading-reference|None"] = "CFAADA326E688B1693DAA13FE423AFADDF1A9CEC10804E7FE1A8E61CF0899A3F",
        ["caption-heading-reference|PdfA2b"] = "5FD5C7F9DDC5E96F758AF2C0A56E82162BF43B6D1913228C3BB785AEFB75B9D5",
        ["caption-heading-reference|PdfA2u"] = "582B42A945453407C86D7B71D26C29646898CE7AF8B9D8C4C650679B6B7920D0",
        ["caption-heading-reference|PdfA2a"] = "9F56B2D526A22BFDC809EFD71A26062996306843B120B7082AED0F848EEAAC53",
        ["caption-heading-reference|PdfUA1"] = "33FC087057E311CECF2C9C8831BE8AE43D6430DC08DE1399E142738005DC1E0A",
        ["tbl-before-wrapper|None"] = "A3969D62CB91C2FBCB1A435724AEA9D253DB45EDBBEB5DCB242EAA8D1D72BC05",
        ["tbl-before-wrapper|PdfA2b"] = "9EA7298E3BB050F4C3975BF87637F385333D71C032C51AD3F061C71D570468EB",
        ["tbl-before-wrapper|PdfA2u"] = "E634FD8935704C7DA212F0CE2113C6ECB7FE04431BE2DACB1648FA92938A4AA0",
        ["tbl-before-wrapper|PdfA2a"] = "2282FADCB703AD1C251C4349E98BEA93CD240C7143CBDB77FBB5CB7F8BCE35E5",
        ["tbl-before-wrapper|PdfUA1"] = "F20EB96393BF1431F75C2C0B8A7480802003DB2636B20DC77AD4F192ED40D3C3",
        ["tbl-in-flow-and-wrapper|None"] = "9C698013AC1CD7086B27C4799F39C8469ACFD0D0C5485307AE3F7FBEAE226B87",
        ["tbl-in-flow-and-wrapper|PdfA2b"] = "6F258EF43CCF5678863D0C19801F9A2114D482F0D2DFF38071405E3E94051C01",
        ["tbl-in-flow-and-wrapper|PdfA2u"] = "A66885C7A7BCCCA7448516E6068568CC8BC995BF01E6EECC3B8AEAD8D5AB754B",
        ["tbl-in-flow-and-wrapper|PdfA2a"] = "42717C0FC0D625F972876C24FE4DAEE8BC9E0AE190C49F2B51D1E78F01CC7FC2",
        ["tbl-in-flow-and-wrapper|PdfUA1"] = "F33B2DDB10B5348C9527D7F8E64D92516C06FEC5C9D30546C78DF15FF20BF411",
        ["ref-heading-paragraph|None"] = "EA7FEB1BC3E83721F1577AC6CAB5D0D201BD7DF2DF04BDA0E0E7830E1906DE55",
        ["ref-heading-paragraph|PdfA2b"] = "2EFA0EA64199EF59FC0242BB747B4436BA4D29BDF96DAE834DD42AD5B225EED2",
        ["ref-heading-paragraph|PdfA2u"] = "71698B16F374A39A34D9B70A1FCCFED5DD0802A5FAA52B8223376C7CCBAFD7C7",
        ["ref-heading-paragraph|PdfA2a"] = "49BB66C2A4D061CE8B7B77AA7808C4ED7E1588CBE31C2C8032DE5248819E44D8",
        ["ref-heading-paragraph|PdfUA1"] = "A8D497C19ECD89870B55D2B6DDD66B3F4A952817C375D3195A84D2D2A03EDAE5",
        ["ref-heading-title|None"] = "CBF216FBAACE024112F46005F371E429C4386537CF7FD26D8120D3E1C50C9309",
        ["ref-heading-title|PdfA2b"] = "DCB684CB7FBC1621227EBBB64F64ABBEFABE45A7A1926247446D197B1E485F42",
        ["ref-heading-title|PdfA2u"] = "B56AFF78DDC13E92824659113DCCB35C2BBCC90DB34BEF988B2C86D6360AF2F9",
        ["ref-heading-title|PdfA2a"] = "6A9C2B490354EAA74C11A332DBA6E4271E9EA54464089765093C930AB9FE6456",
        ["ref-heading-title|PdfUA1"] = "A8D497C19ECD89870B55D2B6DDD66B3F4A952817C375D3195A84D2D2A03EDAE5",
        ["ref-heading-table-cell|None"] = "5BCF87E4412A18E94E6DDA87D128EDBCB8C46F0CAE2D5E5D215C29E9C9F47E37",
        ["ref-heading-table-cell|PdfA2b"] = "B4CBBA3D0CD4EB608E382323393240D143F970B049C4DFB58DDE6BCE227C6DB5",
        ["ref-heading-table-cell|PdfA2u"] = "698196C8E2E1A476F08CBB68C504B11A62086E7F9B3CD0B6BDCDAB5D09FAB000",
        ["ref-heading-table-cell|PdfA2a"] = "255863F6F2AE3DDD83A110B33CF96461298D9552B4EA2BB11523B33913DC9DDE",
        ["ref-heading-table-cell|PdfUA1"] = "7DD0AE81F41E4DA7686C6B494BA7FFE0B92A17AD25F1748C359B07003ADD3E56",
        ["ref-heading-list-item|None"] = "1D98326AD9F300B48C170A68E81AABF95E3AD5793F1DA335037E7CF5AD65B7B7",
        ["ref-heading-list-item|PdfA2b"] = "E6D8287D171017A17564FB2A7362E6BCDBF5972CDFFEAEC70BD89BFD21CD41B1",
        ["ref-heading-list-item|PdfA2u"] = "7D86D0FC73659D81DBAAD0D54C9EE354652120042CC6C7907BD12814BA3C5F13",
        ["ref-heading-list-item|PdfA2a"] = "B03DD62F5419B68283899B263EAE9D1293D07C6B0FBFE262DA868CF9AB0E7D93",
        ["ref-heading-list-item|PdfUA1"] = "D211DB1FA09F59BF9614A319167463E28A6A5E33915BF07AC16C0F40ABC1B0C4",
        ["ref-heading-in-block|None"] = "0C61D47A6483A105AEC760EF13AAC7D9B7CDD9E33A6F25E4E97DCDA2BE3F4958",
        ["ref-heading-in-block|PdfA2b"] = "48FCA850E3DD0F152DCF76F857B9C0EBA7CB7BEA0EF1FA62B0648816502199DC",
        ["ref-heading-in-block|PdfA2u"] = "E9F90A3D82FBDB520EBC71AED90BD0A3245C0DB97DB067AD6278B826E4FDF9A3",
        ["ref-heading-in-block|PdfA2a"] = "300D0016CC76CFE714B4138EAAFEFF45B28C7CF81898FCE9A6C8349691B4256A",
        ["ref-heading-in-block|PdfUA1"] = "049631ADD86DDA214E6D047351FC84BD805BD91B2B5A18D8D62E4041DF3837E3",
        ["ref-heading-in-heading|None"] = "CEBF26BE33D14F5EFC1F87B6013C6F3F9D971215AD3EE568DBC13D1CBD6C3C62",
        ["ref-heading-in-heading|PdfA2b"] = "CEBF26BE33D14F5EFC1F87B6013C6F3F9D971215AD3EE568DBC13D1CBD6C3C62",
        ["ref-heading-in-heading|PdfA2u"] = "CEBF26BE33D14F5EFC1F87B6013C6F3F9D971215AD3EE568DBC13D1CBD6C3C62",
        ["ref-heading-in-heading|PdfA2a"] = "CEBF26BE33D14F5EFC1F87B6013C6F3F9D971215AD3EE568DBC13D1CBD6C3C62",
        ["ref-heading-in-heading|PdfUA1"] = "1C94B328313A9D723C4D3DD2B8FA172CCF93E57736DF5A9C9ACAAB7ECEE8693D",
        ["ref-heading-unnumbered|None"] = "977457C936F12EF37232F356A006305FC82F085C40755C2344EC7E8AAFE6F4D2",
        ["ref-heading-unnumbered|PdfA2b"] = "977457C936F12EF37232F356A006305FC82F085C40755C2344EC7E8AAFE6F4D2",
        ["ref-heading-unnumbered|PdfA2u"] = "977457C936F12EF37232F356A006305FC82F085C40755C2344EC7E8AAFE6F4D2",
        ["ref-heading-unnumbered|PdfA2a"] = "977457C936F12EF37232F356A006305FC82F085C40755C2344EC7E8AAFE6F4D2",
        ["ref-heading-unnumbered|PdfUA1"] = "A8D497C19ECD89870B55D2B6DDD66B3F4A952817C375D3195A84D2D2A03EDAE5",
        ["ref-heading-unknown|None"] = "4CB99612593DCFDB714B2DFBDACC353627219810121D321837D79B2EE2B11322",
        ["ref-heading-unknown|PdfA2b"] = "4CB99612593DCFDB714B2DFBDACC353627219810121D321837D79B2EE2B11322",
        ["ref-heading-unknown|PdfA2u"] = "4CB99612593DCFDB714B2DFBDACC353627219810121D321837D79B2EE2B11322",
        ["ref-heading-unknown|PdfA2a"] = "4CB99612593DCFDB714B2DFBDACC353627219810121D321837D79B2EE2B11322",
        ["ref-heading-unknown|PdfUA1"] = "BCC3C148274DF5FFFAB44415C34639811E0889A81E546EF9E43BF7042ECD4E74",
        ["ref-heading-on-paragraph|None"] = "40F4AC86B87E43D7F7555B9389DD7A549B526C79A8CBFA2D8A7E843A990D1C28",
        ["ref-heading-on-paragraph|PdfA2b"] = "40F4AC86B87E43D7F7555B9389DD7A549B526C79A8CBFA2D8A7E843A990D1C28",
        ["ref-heading-on-paragraph|PdfA2u"] = "40F4AC86B87E43D7F7555B9389DD7A549B526C79A8CBFA2D8A7E843A990D1C28",
        ["ref-heading-on-paragraph|PdfA2a"] = "40F4AC86B87E43D7F7555B9389DD7A549B526C79A8CBFA2D8A7E843A990D1C28",
        ["ref-heading-on-paragraph|PdfUA1"] = "D3B691135BD742862667AE4A798FBA782289A9524DF5FD871A127BA05D8FAD4B",
        ["ref-heading-on-captioned-table|None"] = "ED145DB5317860414190E1149A6A7B319C3B10507786AFE766BDE5BAFC82A09C",
        ["ref-heading-on-captioned-table|PdfA2b"] = "ED145DB5317860414190E1149A6A7B319C3B10507786AFE766BDE5BAFC82A09C",
        ["ref-heading-on-captioned-table|PdfA2u"] = "ED145DB5317860414190E1149A6A7B319C3B10507786AFE766BDE5BAFC82A09C",
        ["ref-heading-on-captioned-table|PdfA2a"] = "ED145DB5317860414190E1149A6A7B319C3B10507786AFE766BDE5BAFC82A09C",
        ["ref-heading-on-captioned-table|PdfUA1"] = "2531ECE0D943900E57967B6CC26132E2BC515E7CD65A41402A5D8C22D3AB63A1",
        ["ref-page-paragraph|None"] = "2FFE3C051606BCB2CE18EBF6DDD451C3BCDB37D7E8E772A65E4DDE535AF3C41D",
        ["ref-page-paragraph|PdfA2b"] = "311ECAE3DA34F134BCE002547177DE60B67BB674B56AF703AC02E4893471F973",
        ["ref-page-paragraph|PdfA2u"] = "849EA79E221A85B65C21627B434277C8BB79719F4C28EE348B69261260C3737D",
        ["ref-page-paragraph|PdfA2a"] = "A4293B83C110E3EE562D42739FE72C1C353488E5CDCE2D98344C3634EF7031DC",
        ["ref-page-paragraph|PdfUA1"] = "D3B691135BD742862667AE4A798FBA782289A9524DF5FD871A127BA05D8FAD4B",
        ["ref-page-captioned-table|None"] = "C05F772E0C89BC31C2F8B423FC25C6D5033756F0F496F48E1D3A5AD48B5CBFFE",
        ["ref-page-captioned-table|PdfA2b"] = "2BB22D8DAA7CAA8A3DD26D8D1044509982A54B137CD34FBDD79DA81010BF2F6B",
        ["ref-page-captioned-table|PdfA2u"] = "42FF1692B0A14DCCC1D22FC6673EB30381CEF559DEBDEF8D53E655288E58961A",
        ["ref-page-captioned-table|PdfA2a"] = "809D3789ABFF8AA051900A0DD45E2E2ABEA33EE61CAEC78CD6F99A828B9AD324",
        ["ref-page-captioned-table|PdfUA1"] = "2531ECE0D943900E57967B6CC26132E2BC515E7CD65A41402A5D8C22D3AB63A1",
        ["ref-page-captioned-image|None"] = "3157CF7F697D3F9005508E30B8857F5FF1500AAA49A9946251270842A9DF32FA",
        ["ref-page-captioned-image|PdfA2b"] = "FBF371E6007FE3DE9A5AE1BD78DDCA30DB89DAB6A99A52F023287DFCF41AD457",
        ["ref-page-captioned-image|PdfA2u"] = "C6461D7F5FB7D552B61403A6350D93F0BDC9B6C4D29654B579EFB8B407F1BFC6",
        ["ref-page-captioned-image|PdfA2a"] = "60DEFE4F2EDD6EBE693088C96DD61D06EDA286F77287085FEE78344D60FA42D2",
        ["ref-page-captioned-image|PdfUA1"] = "42C79E9CC109109BA31925E689B099365B0D5084DAD18716E1781761D38289EF",
        ["ref-page-captioned-list|None"] = "77AF770180422FCAFA752F5C1F92B59DCE5B238C924BA38C7B30DB4AAF0ED854",
        ["ref-page-captioned-list|PdfA2b"] = "2D20314B68710AC7340F2BCC0FF0FFC3C0A07303BFF3AA6326C5F6FCEC3158EF",
        ["ref-page-captioned-list|PdfA2u"] = "D2A07323A613DE384469F1FD57DDE10C9BD0588D9BBF7C543037003FBA1F3D6E",
        ["ref-page-captioned-list|PdfA2a"] = "081CB6E596FF9E94604DDED59AC91557303C534B7A9704F99669177C4C3EF7A7",
        ["ref-page-captioned-list|PdfUA1"] = "104FBD8464B1A69B99D62AC40142E151B598B97D940C115C728B6812534010F0",
        ["ref-page-unknown|None"] = "FA815EE9C42D9FFBED6738B69D957A3C1BB618FFD7D790BDD67A2EE362E4D0B6",
        ["ref-page-unknown|PdfA2b"] = "FA815EE9C42D9FFBED6738B69D957A3C1BB618FFD7D790BDD67A2EE362E4D0B6",
        ["ref-page-unknown|PdfA2u"] = "FA815EE9C42D9FFBED6738B69D957A3C1BB618FFD7D790BDD67A2EE362E4D0B6",
        ["ref-page-unknown|PdfA2a"] = "FA815EE9C42D9FFBED6738B69D957A3C1BB618FFD7D790BDD67A2EE362E4D0B6",
        ["ref-page-unknown|PdfUA1"] = "BCC3C148274DF5FFFAB44415C34639811E0889A81E546EF9E43BF7042ECD4E74",
    };

    public static TheoryData<string> Cells() => [.. CaptionR1Population.Keys()];

    [Fact]
    public void TheRecordedPopulationIsTheGeneratedOne() =>
        Assert.Equal(Recorded.Keys.Order(StringComparer.Ordinal), CaptionR1Population.Keys().Order(StringComparer.Ordinal));

    [Theory]
    [MemberData(nameof(Cells))]
    public void ADocumentWithoutCaptionNumbering_writesTheBytesItWroteBefore(string key)
    {
        var actual = CaptionR1Population.Outcome(key);
        Assert.True(Recorded[key] == actual, $"{key}: the cell hashes to {actual}, recorded {Recorded[key]}");
    }

    // Documents the numbering refuses: one Caption that two elements or two drawing placements reach.
    private static readonly string[] Shared =
    [
        "tbl-twice", "img-twice", "one-caption-image-and-table", "one-caption-two-tables",
        "img-flow-and-artifact-block", "tbl-after-handsplit",
    ];

    // A counted caption whose first run has no style is refused too.
    private static readonly string[] NullStyle = ["img-null-style", "tbl-null-style", "list-null-style"];

    // Documents with no counted placement: the numbering changes no byte of them.
    private static readonly string[] NothingCounted =
    [
        "img-in-artifact-block", "tbl-before-start2", "list-start2", "artifact-block-twice", "tbl-before-wrapper",
        "ref-heading-paragraph", "ref-heading-title", "ref-heading-table-cell", "ref-heading-list-item",
        "ref-heading-in-block", "ref-heading-in-heading", "ref-heading-unnumbered", "ref-heading-unknown",
        "ref-heading-on-paragraph", "ref-page-paragraph", "ref-page-unknown",
    ];

    private static CaptionNumbering Everything() => new()
    {
        Figures = new CaptionCounter { Label = "ZQ", Suffix = ":" },
        Tables = new CaptionCounter { Label = "ZQ", Suffix = ":" },
        Lists = new CaptionCounter { Label = "ZQ", Suffix = ":" },
    };

    /// <summary>
    /// With all three counters set, a document with a counted placement writes other bytes, with the
    /// number in the file (a fixture that does not hold it proves nothing), a document that the
    /// numbering refuses is refused, and one with no counted placement writes the bytes it wrote
    /// without the numbering.
    /// </summary>
    [Theory]
    [MemberData(nameof(Cells))]
    public void ADocumentWithAllThreeCountersSet_changesExactlyTheDocumentsWithACountedPlacement(string key)
    {
        var context = key.Split('|')[0];
        var plain = CaptionR1Population.Variants(key).ToList();
        var numbered = CaptionR1Population.Variants(key, doc => doc.CaptionNumbering = Everything()).ToList();
        Assert.Equal(plain.Count, numbered.Count);

        for (var i = 0; i < plain.Count; i++)
        {
            var (variant, basePdf, baseResult) = plain[i];
            var (_, pdf, result) = numbered[i];
            var where = $"{key} {variant}";

            if (Shared.Contains(context))
            {
                Assert.True(basePdf is not null, $"{where}: the document did not save without numbering: {baseResult}");
                Assert.True(pdf is null && result.StartsWith("InvalidOperationException:", StringComparison.Ordinal), $"{where}: not refused: {result}");
            }
            else if (NullStyle.Contains(context))
            {
                Assert.True(basePdf is not null, $"{where}: the document did not save without numbering: {baseResult}");
                Assert.True(pdf is null && result.StartsWith("InvalidOperationException:", StringComparison.Ordinal), $"{where}: not refused: {result}");
            }
            else if (basePdf is null)
            {
                // Refused without numbering for its own reasons (a reference the claim or the document does not allow).
                Assert.True(pdf is null, $"{where}: refused without numbering, saved with it");
                Assert.Equal(baseResult, result);
            }
            else if (NothingCounted.Contains(context))
            {
                Assert.True(pdf is not null && pdf.AsSpan().SequenceEqual(basePdf), $"{where}: the bytes changed, though nothing is counted");
            }
            else
            {
                Assert.True(pdf is not null, $"{where}: refused with numbering: {result}");
                Assert.False(pdf.AsSpan().SequenceEqual(basePdf), $"{where}: the bytes did not change, though a placement is counted");
                AssertTheNumberIsInTheFile(pdf, key);
            }
        }
    }

    // The counters of Everything() with ChapterLevel written out as null, the value a counter that does not
    // set it has.
    private static CaptionNumbering EverythingWithNullChapterLevel() => new()
    {
        Figures = new CaptionCounter { Label = "ZQ", Suffix = ":", ChapterLevel = null },
        Tables = new CaptionCounter { Label = "ZQ", Suffix = ":", ChapterLevel = null },
        Lists = new CaptionCounter { Label = "ZQ", Suffix = ":", ChapterLevel = null },
    };

    // SHA-256 of the results of every cell of the population, saved with EverythingWithNullChapterLevel()
    // (the population's own variants with and without heading numbering). Taken from main c99ee72c in a
    // detached worktree, before the caption reference existed, with the population's reference documents.
    private const string NumberedWithoutChapterLevelRecorded = "72CC4695D160CF124250012096B83D9F2CDD454DEC811F05F3FBF0DF6382AB11";

    /// <summary>
    /// A counter with <c>ChapterLevel = null</c> writes what a counter wrote before the property existed, for
    /// every document of the population, refusals included.
    /// </summary>
    [Fact]
    public void ACounterWithANullChapterLevel_writesWhatItWroteBefore()
    {
        var all = string.Join(
            "\n", CaptionR1Population.Keys().Select(key => key + "=" + CaptionR1Population.Outcome(key, doc => doc.CaptionNumbering = EverythingWithNullChapterLevel())));
        var actual = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(all)));
        Assert.True(NumberedWithoutChapterLevelRecorded == actual, $"the population hashes to {actual}, recorded {NumberedWithoutChapterLevelRecorded}");
    }

    // The label of the numbering above, in the first line of a caption: a literal string for a standard
    // font, the glyph ids of DejaVu Sans for an embedded one.
    private static void AssertTheNumberIsInTheFile(byte[] pdf, string key)
    {
        var content = string.Concat(PageContents(pdf));
        var embedded = !key.EndsWith("|None", StringComparison.Ordinal);
        var needle = embedded ? HexOf(DejaVuPath, "ZQ ").Trim('<', '>') : "(ZQ ";
        Assert.True(content.Contains(needle, StringComparison.Ordinal), $"{key}: the file holds no caption number");
    }
}
