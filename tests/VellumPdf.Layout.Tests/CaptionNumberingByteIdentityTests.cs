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
        // #587: the cells with an image in a tagged file were re-recorded; a Figure now has a Layout
        // BBox. With that switched off, this build gave the digests they replace.
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["img-flow|None"] = "6C9AA260E82108DEE1516D0C43C961D5071EC718F0ECAF4099AFE86B7E5FBCAB",
        ["img-flow|PdfA2b"] = "7481A76DFC7824AEE4B581D0CD0A1AE7F2FD80006B0FB5326A842587524E775D",
        ["img-flow|PdfA2u"] = "8A09909241E021D0C73A8A28B52CDF9C3C2EDCA1B2E9C6C5974BF54C0A5FDAFB",
        ["img-flow|PdfA2a"] = "2FA4DE74FF3128B9D1D5B6EEDC81B3CB77E7251C35EB13D6CCBB5F8994B8AB1A",
        ["img-flow|PdfUA1"] = "987F2D52D3B7E6762D7EFB24374067B41F568D5F87585BBF6321FAF41828E4E1",
        ["tbl-before-flow|None"] = "00204093C515E25F35B0410FED2A0419B55F0C8F84E31962686B886851AC3751",
        ["tbl-before-flow|PdfA2b"] = "8B0EA9FFFE055B5C71A555AB3F6775B187E65E688704F7174202C923D5F2A1BE",
        ["tbl-before-flow|PdfA2u"] = "8F21BFE8190C8F4A9C8433161DD55AE2E09F268C26D8FE155418A5D97BF984DB",
        ["tbl-before-flow|PdfA2a"] = "B60F82AF5CC8007985935FEE9890365E36A938FD4F8F0F74F331FAE6B37929D8",
        ["tbl-before-flow|PdfUA1"] = "5A70D02F2CD91C6528AADFE84F9960D30C24FE01B4EA8A67A428E6CA3E06C47A",
        ["tbl-after-flow|None"] = "352E9D661B159A59789593BC9BC103DAECF17EF712A3D171353C8E772DD6BC5D",
        ["tbl-after-flow|PdfA2b"] = "60F5AF9DC09A925CBCA763A20BC8B11741CDC5A84F03266F80C22F6B187DC45A",
        ["tbl-after-flow|PdfA2u"] = "AEF7CE0D655B4E3FA2B8B894FC6E19519E4F2F6DF2F312758B66C2FDB725DC0E",
        ["tbl-after-flow|PdfA2a"] = "6ECC23353991376D895881BF95DC297AD5750261802ACCAD09329F6DC7353983",
        ["tbl-after-flow|PdfUA1"] = "9670349ED8AB84B75744E1BB601302EE52099A055B0FFF03EA59697EF5421AE6",
        ["list-before-flow|None"] = "788444060C025CEBCA4DD58A12440565322C3AB00BECFF7A96BA7775D7C94898",
        ["list-before-flow|PdfA2b"] = "24555993FE3072B10C282B441288C77179F843B3417912EA90EA9C29DD5C3B6F",
        ["list-before-flow|PdfA2u"] = "DA7D567F78AFFB3059B03A30AAAA2B8C9E4A3E28160772421FED4F2239098778",
        ["list-before-flow|PdfA2a"] = "CAB19D5CA63CB57FB4D6212D6D81AD5BB00A190B11DF8846EE2BA66DEA192124",
        ["list-before-flow|PdfUA1"] = "9AB5E663876FEC929CC0381884F578AA532F68743848E02D38514697397196A5",
        ["list-no-items|None"] = "6F27AA763F276DFFE497765B82A61B0708080497F17EFA005287EC83215FDA1B",
        ["list-no-items|PdfA2b"] = "9148B175249503E9C51839E6ED7FA44E58E7EE80C09437C65BF6415246C6A587",
        ["list-no-items|PdfA2u"] = "F072312DF1829F9365E402BCDD215468A923AC14F7742EF03BC470A55144380E",
        ["list-no-items|PdfA2a"] = "87E01A7449C36759A38BC3313B7B38438EA8BD2EA02269A71162545C14D81CB4",
        ["list-no-items|PdfUA1"] = "62EB20FC300D712DA4D579C38C2484A990339F0DDAB24E16EBF608AE61C8FE15",
        ["tbl-before-split|None"] = "E95CE29714F838B2AB69A0B14991721FB0AC74935CF99BE287AF40E175460EE1",
        ["tbl-before-split|PdfA2b"] = "7AF23EFC8DFE6EEA70429C363878260DDAC1CF19235A739426C1B53D1A5BDB2A",
        ["tbl-before-split|PdfA2u"] = "4542C4992F4B9CD35AAD7FD4CA2C0E5937F47241B701CF748E4B34E71303EBE8",
        ["tbl-before-split|PdfA2a"] = "435C83245BF621370F8E49BB30ECD341694E8BB7FCE9620391E813D554FFE64F",
        ["tbl-before-split|PdfUA1"] = "DE9FF1F568F36808E2965402AF0AE8859B7167F2BEC9D6CD52CE2B9B8EB20388",
        ["tbl-after-split|None"] = "7D9D57250F71D061294D0CFFD5A0C1AF743EC476721515014FCACCCD2B17EF05",
        ["tbl-after-split|PdfA2b"] = "1CA77AC4610FF2BC0532A837A4B3DA4CA3173F78B3757366FDE68912CACE1B22",
        ["tbl-after-split|PdfA2u"] = "575A88C5809A53CFB2DAA76765AE0043BF04E807F7CDC12D94AF1F9B6EB94DD5",
        ["tbl-after-split|PdfA2a"] = "7447A13B4BF9405F6B03ED6A8DD1FFF1DA38E4E090020016FC98A5BE503E4688",
        ["tbl-after-split|PdfUA1"] = "06AA9C40A7DE0415F41994FAFBC23CE5B334727C16294C5E4E2FC2915245FD5B",
        ["list-split|None"] = "BFDEAB75802F912CB46E284F78B7AA0055D991661557A6DFF53E2EDC9DD60EFD",
        ["list-split|PdfA2b"] = "3EC9CC69E0FF0255A93BD4039D8A8A8CE2E4A11D51773C10F479A1F3886C0CD9",
        ["list-split|PdfA2u"] = "157A5055C2C24696F502B17BA51C3675F8DD304B12CEC0E6B1A7B3E7B04E6A62",
        ["list-split|PdfA2a"] = "267A9A4DB1A4D0A316F5132036C27986E5EECEDF4A41C21F88FDFD7A14148013",
        ["list-split|PdfUA1"] = "4E045792E35CDC3D53D40000ED271F0B30F731D60215C8A91F61F217E3F3C9D2",
        ["img-in-block|None"] = "AA7DB40BB3DF6D7C7568F73D83FCE9EF4C291C9C0EBB5E58DFB317A582FCC10F",
        ["img-in-block|PdfA2b"] = "5A58B1EE810586B068F2445DFF4BBA1BA9B15D90FDAE4224608A4E28704BA282",
        ["img-in-block|PdfA2u"] = "75A337C234B7B4E8D0F7BEE977778DA0A6CAD8BAB624BE7CD4AF02C8B285802D",
        ["img-in-block|PdfA2a"] = "47F1578428978B07EC04E90CAF3BD2D6ACEF1462561781A6A00D62A9222E34CF",
        ["img-in-block|PdfUA1"] = "7F18CAD755DF8A61A31A374E9C00C24D2174EB9CAB49494D460F45C95529C425",
        ["img-in-artifact-block|None"] = "81F28C26EDFB285BA0642CFA2E4D942D53E0BFD956F9308627149B135452CF4B",
        ["img-in-artifact-block|PdfA2b"] = "5A58B1EE810586B068F2445DFF4BBA1BA9B15D90FDAE4224608A4E28704BA282",
        ["img-in-artifact-block|PdfA2u"] = "75A337C234B7B4E8D0F7BEE977778DA0A6CAD8BAB624BE7CD4AF02C8B285802D",
        ["img-in-artifact-block|PdfA2a"] = "ADD25CA01E8115EA839F899998BDA5843A6BDE4BF455E7B1EB6A8D016C0794FB",
        ["img-in-artifact-block|PdfUA1"] = "914D93E9C485D1E75B0D56791B12BFD0101E41E625D341926157DDF503106ACC",
        ["tbl-before-renderer|None"] = "00204093C515E25F35B0410FED2A0419B55F0C8F84E31962686B886851AC3751",
        ["tbl-before-renderer|PdfA2b"] = "8B0EA9FFFE055B5C71A555AB3F6775B187E65E688704F7174202C923D5F2A1BE",
        ["tbl-before-renderer|PdfA2u"] = "8F21BFE8190C8F4A9C8433161DD55AE2E09F268C26D8FE155418A5D97BF984DB",
        ["tbl-before-renderer|PdfA2a"] = "B60F82AF5CC8007985935FEE9890365E36A938FD4F8F0F74F331FAE6B37929D8",
        ["tbl-before-renderer|PdfUA1"] = "5A70D02F2CD91C6528AADFE84F9960D30C24FE01B4EA8A67A428E6CA3E06C47A",
        ["tbl-after-renderer|None"] = "352E9D661B159A59789593BC9BC103DAECF17EF712A3D171353C8E772DD6BC5D",
        ["tbl-after-renderer|PdfA2b"] = "60F5AF9DC09A925CBCA763A20BC8B11741CDC5A84F03266F80C22F6B187DC45A",
        ["tbl-after-renderer|PdfA2u"] = "AEF7CE0D655B4E3FA2B8B894FC6E19519E4F2F6DF2F312758B66C2FDB725DC0E",
        ["tbl-after-renderer|PdfA2a"] = "6ECC23353991376D895881BF95DC297AD5750261802ACCAD09329F6DC7353983",
        ["tbl-after-renderer|PdfUA1"] = "9670349ED8AB84B75744E1BB601302EE52099A055B0FFF03EA59697EF5421AE6",
        ["list-renderer|None"] = "788444060C025CEBCA4DD58A12440565322C3AB00BECFF7A96BA7775D7C94898",
        ["list-renderer|PdfA2b"] = "24555993FE3072B10C282B441288C77179F843B3417912EA90EA9C29DD5C3B6F",
        ["list-renderer|PdfA2u"] = "DA7D567F78AFFB3059B03A30AAAA2B8C9E4A3E28160772421FED4F2239098778",
        ["list-renderer|PdfA2a"] = "CAB19D5CA63CB57FB4D6212D6D81AD5BB00A190B11DF8846EE2BA66DEA192124",
        ["list-renderer|PdfUA1"] = "9AB5E663876FEC929CC0381884F578AA532F68743848E02D38514697397196A5",
        ["img-renderer|None"] = "6C9AA260E82108DEE1516D0C43C961D5071EC718F0ECAF4099AFE86B7E5FBCAB",
        ["img-renderer|PdfA2b"] = "7481A76DFC7824AEE4B581D0CD0A1AE7F2FD80006B0FB5326A842587524E775D",
        ["img-renderer|PdfA2u"] = "8A09909241E021D0C73A8A28B52CDF9C3C2EDCA1B2E9C6C5974BF54C0A5FDAFB",
        ["img-renderer|PdfA2a"] = "2FA4DE74FF3128B9D1D5B6EEDC81B3CB77E7251C35EB13D6CCBB5F8994B8AB1A",
        ["img-renderer|PdfUA1"] = "987F2D52D3B7E6762D7EFB24374067B41F568D5F87585BBF6321FAF41828E4E1",
        ["tbl-before-start2|None"] = "A86EC7B2FDF46776614D3E7F9A8CDEA58309B69E367A0D7134A04B11ECBA48A2",
        ["tbl-before-start2|PdfA2b"] = "000E46FAB860E89C8A3EF299D25F1A6A47543E3E2ADC28B424E5019C139249C4",
        ["tbl-before-start2|PdfA2u"] = "D14470112D4A28489E104F224C3C2D77177F506B2A2D189E5E4B4DC594607390",
        ["tbl-before-start2|PdfA2a"] = "867F03E293D0B14047DA5B6BA8087B25E7A41D222F42645671C0E3FD90AE0DED",
        ["tbl-before-start2|PdfUA1"] = "02BF25600147E888CD1C7AB1093EE5B0AA945D49D6D507E4A3D852E254C08D0C",
        ["tbl-after-start2|None"] = "EC0EC55B85D29FF6AA8E5A986B1545E9693589E57A1303979CE4363DEA8014DB",
        ["tbl-after-start2|PdfA2b"] = "34A3B5530DD51FA734E4811CAFF8BC0F57279192E1532A90EE144C2701F15044",
        ["tbl-after-start2|PdfA2u"] = "13715EFFB390CA548642BD70489308C464D9E16B7E152E3015E8084B4CDC9C90",
        ["tbl-after-start2|PdfA2a"] = "7DBBB5798C8E56D279B6FBA85409D509A2F1928E01AA38236C1AC9BFFDD4ADCA",
        ["tbl-after-start2|PdfUA1"] = "B8A8DC10222D8741EACB5AACFB98AC12306698AD8B7E7758434364C64CF627AA",
        ["list-start2|None"] = "C7FB46DBA71BA6D8C223E657B412A649CD2D03C8E165A7B53FE0A15D793A9953",
        ["list-start2|PdfA2b"] = "1F7D78C96E0E597555404458E9AB1CEFC2A5FE2CE30A5C1B732FB394F40C4455",
        ["list-start2|PdfA2u"] = "1446A82CB8888FBF4EC784829A7391DB859D41CD2016048FCC9795238635EDD3",
        ["list-start2|PdfA2a"] = "6453008FB79D7F45A17CBCCC8D1041622EB28B76781007F8B3BB9E9410B5C469",
        ["list-start2|PdfUA1"] = "EEE635EA767AF8816EA5BE2F8BF3D42878306B26D198C1C7DC01D7F5E9D35AD0",
        ["tbl-before-handsplit|None"] = "0F6FE4E2A2FBE6DDC6DB3FF3CD3CA07BAA73045D61C979325594043E94AC6EFE",
        ["tbl-before-handsplit|PdfA2b"] = "556D86230264539F09C3893A4025E8A58E4A7DCFEA2046646BF62B177DC30F04",
        ["tbl-before-handsplit|PdfA2u"] = "7E239F30E54497CF7E0DA46EA63A5A0F5E7BA0CB5D3E3899E7B771AC9FDA4BBA",
        ["tbl-before-handsplit|PdfA2a"] = "3C3DE6D7D3B815C47CC4FB728E6BE3EB51EAAFD12EC6C7AACEA92DB60DBE1113",
        ["tbl-before-handsplit|PdfUA1"] = "0891FC06A2F460EA78FA4F5ED7AEE6E3C84247DCB910405E92B9403DCD927FAE",
        ["tbl-after-handsplit|None"] = "E164475C24DA36D74194ACD5C21419714DBE85E2EB0B29A0E15E72C27A77EC3F",
        ["tbl-after-handsplit|PdfA2b"] = "9C7B2D9BBAA0FD632E458B1E0ECD4527572F3ECB7186B9789F5D8BEFE35AB24D",
        ["tbl-after-handsplit|PdfA2u"] = "0C1302BFBC9E28DE5D64ECB15AB27A1671B2F7487E9F9B5D558DC16B5419D3E1",
        ["tbl-after-handsplit|PdfA2a"] = "EB82B849BC7A78DCBB566BE9602ADB8021B4ABB0F5803E4E0D0DC644A668E21B",
        ["tbl-after-handsplit|PdfUA1"] = "F65AD3E6F6B5523525BA1AE4409D92D1E4A8667A44B1DDF2761AD5B363311585",
        ["list-handsplit|None"] = "0B63D522E93D1E2E73ACEA9825BDABF67CCFEED2BEC5204D2734EC18B56E6516",
        ["list-handsplit|PdfA2b"] = "E2D4F87A7A320CED6D26EE6F470D2D1858709E495314401EC0E81FDB4C5B012C",
        ["list-handsplit|PdfA2u"] = "C390C4969E09425C25F46634D1068D18A4A17290438F21853AB305B55091AE37",
        ["list-handsplit|PdfA2a"] = "378C7D49E333D71939B0EFCD0C69661EB02B43F9727173434F403D7AFA8148D9",
        ["list-handsplit|PdfUA1"] = "68D4174E72F658633807B83FEC60A61DC9AEA273FB109A82B30B0909BA779170",
        ["img-null-style|None"] = "6C9AA260E82108DEE1516D0C43C961D5071EC718F0ECAF4099AFE86B7E5FBCAB",
        ["img-null-style|PdfA2b"] = "7481A76DFC7824AEE4B581D0CD0A1AE7F2FD80006B0FB5326A842587524E775D",
        ["img-null-style|PdfA2u"] = "8A09909241E021D0C73A8A28B52CDF9C3C2EDCA1B2E9C6C5974BF54C0A5FDAFB",
        ["img-null-style|PdfA2a"] = "2FA4DE74FF3128B9D1D5B6EEDC81B3CB77E7251C35EB13D6CCBB5F8994B8AB1A",
        ["img-null-style|PdfUA1"] = "987F2D52D3B7E6762D7EFB24374067B41F568D5F87585BBF6321FAF41828E4E1",
        ["tbl-null-style|None"] = "00204093C515E25F35B0410FED2A0419B55F0C8F84E31962686B886851AC3751",
        ["tbl-null-style|PdfA2b"] = "8B0EA9FFFE055B5C71A555AB3F6775B187E65E688704F7174202C923D5F2A1BE",
        ["tbl-null-style|PdfA2u"] = "8F21BFE8190C8F4A9C8433161DD55AE2E09F268C26D8FE155418A5D97BF984DB",
        ["tbl-null-style|PdfA2a"] = "B60F82AF5CC8007985935FEE9890365E36A938FD4F8F0F74F331FAE6B37929D8",
        ["tbl-null-style|PdfUA1"] = "5A70D02F2CD91C6528AADFE84F9960D30C24FE01B4EA8A67A428E6CA3E06C47A",
        ["list-null-style|None"] = "788444060C025CEBCA4DD58A12440565322C3AB00BECFF7A96BA7775D7C94898",
        ["list-null-style|PdfA2b"] = "24555993FE3072B10C282B441288C77179F843B3417912EA90EA9C29DD5C3B6F",
        ["list-null-style|PdfA2u"] = "DA7D567F78AFFB3059B03A30AAAA2B8C9E4A3E28160772421FED4F2239098778",
        ["list-null-style|PdfA2a"] = "CAB19D5CA63CB57FB4D6212D6D81AD5BB00A190B11DF8846EE2BA66DEA192124",
        ["list-null-style|PdfUA1"] = "9AB5E663876FEC929CC0381884F578AA532F68743848E02D38514697397196A5",
        ["artifact-block-twice|None"] = "84F48ADD0C4D6B85AFD5666C5325D804FED65DF16D7AAAED7F5D5505DC128127",
        ["artifact-block-twice|PdfA2b"] = "FFD8E146763B82DE05C61E88AD7B38216BFCD2D33ED10F47327DF6F6FA12A939",
        ["artifact-block-twice|PdfA2u"] = "8C43535087D1A9CDF7D7165F7DD1EBE37F9426F28CE1E8CE1BB8D15EAA122F61",
        ["artifact-block-twice|PdfA2a"] = "D516573E4B253D0EC44C5042537933F1A9C9101427F33F77A691A348B3E18A7F",
        ["artifact-block-twice|PdfUA1"] = "1C9B4FB42A3C3A8C1BC6ABAE8873F5A9245BF0ED99CDCE7589D7947C6AB8886A",
        ["tbl-twice|None"] = "25B63653F45C0F994845392F6E0AE3B1CB764FA8BD71CECE92D4A5660020F7B2",
        ["tbl-twice|PdfA2b"] = "370716C5DDF248CE4DEEB7B3575518A54541D4C697D7F6009129386DF3DC9676",
        ["tbl-twice|PdfA2u"] = "CF26A6705F4F3D5E17310C65EA35D965CC1463F05C520A93C439F532949021ED",
        ["tbl-twice|PdfA2a"] = "46071D265D694A27DA5242DAF4F17E8CA24BDFF5F7B4A02E08E68C69EEFCD78A",
        ["tbl-twice|PdfUA1"] = "02704DB137107E80F981807327EC825DF5A56ADE2A11039FD49A942D57425029",
        ["img-twice|None"] = "61F1783625D0726046DC2C96B2F3214FF8B97D2E5EFE97EFF199738C45AF9943",
        ["img-twice|PdfA2b"] = "AE1CD1988738F7C19FA3FF000E6E4C2E98922D915FDF8E38F6BE0D2083B740FA",
        ["img-twice|PdfA2u"] = "AB51C4AF0FEFC6042E15A7AF13923B803B5DEC9F9947B9C62815A32A1E066F01",
        ["img-twice|PdfA2a"] = "67599BC157F41FD23E23D342F34B46CC9D8E131B59EA5047FB889A3CCA2DC021",
        ["img-twice|PdfUA1"] = "09BFF7EEF84120DE286F451E75546A54C6268B735A449231CC88C85ECA49EE94",
        ["one-caption-image-and-table|None"] = "8584F4BC48E78F46E56A561D3555F3491E4A481FC2FC6D41FBD39BB2BAADA494",
        ["one-caption-image-and-table|PdfA2b"] = "B0E0D5E002F3D1F5ABBB49F0BF9804B0E8FC0EE3BB21433CA88229FBD1A47AAF",
        ["one-caption-image-and-table|PdfA2u"] = "19592B621E4319EF5FE607E8928A619E9F39B8329F0ACE1486AAB39FAA2880EB",
        ["one-caption-image-and-table|PdfA2a"] = "20BDA4BB01CF1763BF8F0A1CA3055947FC80E34068E7CFDB67B7C7FEE3EE00E6",
        ["one-caption-image-and-table|PdfUA1"] = "B3F7C99AD435634D8FC5F03F3441186A97F31E76D1A2D3FFA10602989D79CBC5",
        ["one-caption-two-tables|None"] = "25B63653F45C0F994845392F6E0AE3B1CB764FA8BD71CECE92D4A5660020F7B2",
        ["one-caption-two-tables|PdfA2b"] = "370716C5DDF248CE4DEEB7B3575518A54541D4C697D7F6009129386DF3DC9676",
        ["one-caption-two-tables|PdfA2u"] = "CF26A6705F4F3D5E17310C65EA35D965CC1463F05C520A93C439F532949021ED",
        ["one-caption-two-tables|PdfA2a"] = "46071D265D694A27DA5242DAF4F17E8CA24BDFF5F7B4A02E08E68C69EEFCD78A",
        ["one-caption-two-tables|PdfUA1"] = "02704DB137107E80F981807327EC825DF5A56ADE2A11039FD49A942D57425029",
        ["img-flow-and-artifact-block|None"] = "51C170CDE211A35B72B8B4126A41E1749A643504C4E2AC3DF1D38A9FCD29E62E",
        ["img-flow-and-artifact-block|PdfA2b"] = "9E467FFE669202EB73793CFBBAF2EA8BD504E97BA50B99B1B0926DE61CA630DF",
        ["img-flow-and-artifact-block|PdfA2u"] = "7B7DD2DBE2445ED2924A907CD091D17422F842DE5468D2826D12F0AE355EC3B6",
        ["img-flow-and-artifact-block|PdfA2a"] = "C6A7CBE4A4FF42914E50DAA8B421149F1977B2482C143C0439575F4EC494EFC7",
        ["img-flow-and-artifact-block|PdfUA1"] = "ED5FC0B77B76812A57887F02458C763DADB3567A762D5325B454351EBE0E2C1D",
        ["caption-run-anchor|None"] = "5DF168AFD2E50E285C4532BF8C6372AB27B8E734258A4455B269D6E6BE519EE2",
        ["caption-run-anchor|PdfA2b"] = "09B48660E9F06CE35E18CD8535EF554D505CF4A17E5473B079BAADFB1090BFE8",
        ["caption-run-anchor|PdfA2u"] = "66D4923D1A5DDD4471FAD5AE9C45DAE252998D9975E5E0BFAAE0991BDFF85B13",
        ["caption-run-anchor|PdfA2a"] = "55345C63F125B1D0CD08515107CAB10D0604665B768B70A452388BF5DBC3A3FA",
        ["caption-run-anchor|PdfUA1"] = "BDDD67EC8401A48926D60789573F860A8C6461185920B951836CAD4965278D39",
        ["caption-page-reference|None"] = "BF635469057B94D49A2293437A70BAEC965659A500226C26F5C757E75D858FE7",
        ["caption-page-reference|PdfA2b"] = "901068F1E5852D36FC4E139E3E15B8A0554C8DF05627CF92A041A44FEA2127FF",
        ["caption-page-reference|PdfA2u"] = "048DEF03830C3F068F29C152F8BCE38A770493B165C149796E5D7B19C28413EB",
        ["caption-page-reference|PdfA2a"] = "3370B5FB319CE2C1526DDE940FA895A15D00141D8030138D3A0C30FAE00800EC",
        // #550 and #587: re-recorded for a tagged link and a Figure BBox; without the box, main's value.
        ["caption-page-reference|PdfUA1"] = "199811AB28FD3C03B8F9CB54F9A94FDC2340F0B2BFB0CABE84EA1A13DD5A5A58",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["caption-heading-reference|None"] = "F485D4AFC9B99C8080AB38440BF976078A43D0A09A8D0D5CB6DFEF73FCCCEDC5",
        ["caption-heading-reference|PdfA2b"] = "03FEB9BFBBCEC8BE655B4649C354F27B1AAC8105EC8470B5E47F9A8047BCDED5",
        ["caption-heading-reference|PdfA2u"] = "6B88EB4AE6D5F64D691A7C945609C03A1023CCBF5E105F55B7B724518A3C938A",
        ["caption-heading-reference|PdfA2a"] = "67341B262E04D3D0948839F0792C9D49543FE6F1FFE760CF9EA461C5CF05DC3B",
        // #550 and #587: re-recorded for a tagged link and a Figure BBox; without the box, main's value.
        ["caption-heading-reference|PdfUA1"] = "757681B329B55C00D1E6148C4AECC02AB7B59096F356AC468931E6BA12074B57",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["tbl-before-wrapper|None"] = "00204093C515E25F35B0410FED2A0419B55F0C8F84E31962686B886851AC3751",
        ["tbl-before-wrapper|PdfA2b"] = "8B0EA9FFFE055B5C71A555AB3F6775B187E65E688704F7174202C923D5F2A1BE",
        ["tbl-before-wrapper|PdfA2u"] = "8F21BFE8190C8F4A9C8433161DD55AE2E09F268C26D8FE155418A5D97BF984DB",
        ["tbl-before-wrapper|PdfA2a"] = "B60F82AF5CC8007985935FEE9890365E36A938FD4F8F0F74F331FAE6B37929D8",
        ["tbl-before-wrapper|PdfUA1"] = "5A70D02F2CD91C6528AADFE84F9960D30C24FE01B4EA8A67A428E6CA3E06C47A",
        ["tbl-in-flow-and-wrapper|None"] = "25B63653F45C0F994845392F6E0AE3B1CB764FA8BD71CECE92D4A5660020F7B2",
        ["tbl-in-flow-and-wrapper|PdfA2b"] = "370716C5DDF248CE4DEEB7B3575518A54541D4C697D7F6009129386DF3DC9676",
        ["tbl-in-flow-and-wrapper|PdfA2u"] = "CF26A6705F4F3D5E17310C65EA35D965CC1463F05C520A93C439F532949021ED",
        ["tbl-in-flow-and-wrapper|PdfA2a"] = "46071D265D694A27DA5242DAF4F17E8CA24BDFF5F7B4A02E08E68C69EEFCD78A",
        ["tbl-in-flow-and-wrapper|PdfUA1"] = "02704DB137107E80F981807327EC825DF5A56ADE2A11039FD49A942D57425029",
        ["ref-heading-paragraph|None"] = "529DF3B128A507F71BD8FAE9648027B0787734A42C6E00E80EB915561DC69A3C",
        ["ref-heading-paragraph|PdfA2b"] = "B5916BD3CAAA55CF634CC812FD11365B99D9E41CCE9D251EE3E1D2899BBCAAB3",
        ["ref-heading-paragraph|PdfA2u"] = "2AE3336539B5CB5873752FB1A91E80F2EE7BC6AA87BDAB3C339981DED8F0DB1A",
        ["ref-heading-paragraph|PdfA2a"] = "DA08A6B52E222D06FC313CF98A94353B7DBBE6F03E0992B8794C31C7B0D0BD3C",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-heading-paragraph|PdfUA1"] = "6F2A9D9973F731962600473DDCD4934CC7FC77E595AAFD8EA5D0EDF77CAF5B77",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["ref-heading-title|None"] = "415FDDB1F5588832CD2E14AB3D524334A256797AA1EFAB7C3FA8269D4FF5656F",
        ["ref-heading-title|PdfA2b"] = "04748DFABEA6A5E7F432F2C8123A2B9468E91900565DD70C59FEFA22AB88ADA4",
        ["ref-heading-title|PdfA2u"] = "36226BAC3A61C6B5041BBCB9CAA4CD5D61F34F1AF58685B963064D7D878F87B8",
        ["ref-heading-title|PdfA2a"] = "483BED1E5018DD01FD7D6967490F02D84F46DA9FECBE92300D296D5C99BD8BD9",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-heading-title|PdfUA1"] = "F56A6FC2121125B8A7B281731C9A93ACED21B5B3AE58A562C8B8FE6101383502",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["ref-heading-table-cell|None"] = "608D7A7C0978C6820D6501FD0797C45F924891B33E8382F0268ED8342F19B2E1",
        ["ref-heading-table-cell|PdfA2b"] = "8604EADC68161D0C5A035DECFBCBDA979B47EF9B365D3FFA940F3E9FE201C55A",
        ["ref-heading-table-cell|PdfA2u"] = "A2584D94C6DB7D04E8228092EE287BCAD10DBCCBF242BD29B44D0DD54FC35944",
        ["ref-heading-table-cell|PdfA2a"] = "F16B82BC90E412A61918802B70FB266C666F244AE111690F689720CCE554C1CA",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-heading-table-cell|PdfUA1"] = "A817D79F48A238AF80D8BE45FC58673ADB44FE8608C3A9040779D6BDA13A2C9B",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["ref-heading-list-item|None"] = "5701931CDC9D23C1E9B2A0F62838552F19AC479317073A915ECAF4A6F4E9A999",
        ["ref-heading-list-item|PdfA2b"] = "C64234A9C4406341FDF73B4CB69318250B95EF2FD402EC50C9F9D9D679D90129",
        ["ref-heading-list-item|PdfA2u"] = "07A62A6FFFDBE3BE4108192570B61BBC46A12A674E20A31A3ABCA18B24BFE602",
        ["ref-heading-list-item|PdfA2a"] = "C840B1A1253A3820D4E8CE592437A168556774DAA41AB251A108F9B7551D1B08",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-heading-list-item|PdfUA1"] = "8CB791C8FFEC536D9EF1C8A9CAA8871954AFB4F86104621AE62E859605E2E27E",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["ref-heading-in-block|None"] = "F1AB66B9505CE6249E35387B8766DDB7130CDE98575DDD390DACB35B6BEBB22F",
        ["ref-heading-in-block|PdfA2b"] = "3007C17BEE0D27625329EE7F579BECCB5590CE27004F140D438BE904EA9B67DF",
        ["ref-heading-in-block|PdfA2u"] = "A7A6B54619A67F8C0F20ADDA02524A6EE653821F9DEAC81D170D6EE14E25EDBE",
        ["ref-heading-in-block|PdfA2a"] = "317957628B2714BBE64D02D48C155774FD59B7F27A58EA9379462C7100A03631",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-heading-in-block|PdfUA1"] = "F3D7FFD0E9DC753B2556654AA6672FCDC54C65451CDCEBE109AF76A9F163DDC4",
        ["ref-heading-in-heading|None"] = "CEBF26BE33D14F5EFC1F87B6013C6F3F9D971215AD3EE568DBC13D1CBD6C3C62",
        ["ref-heading-in-heading|PdfA2b"] = "CEBF26BE33D14F5EFC1F87B6013C6F3F9D971215AD3EE568DBC13D1CBD6C3C62",
        ["ref-heading-in-heading|PdfA2u"] = "CEBF26BE33D14F5EFC1F87B6013C6F3F9D971215AD3EE568DBC13D1CBD6C3C62",
        ["ref-heading-in-heading|PdfA2a"] = "CEBF26BE33D14F5EFC1F87B6013C6F3F9D971215AD3EE568DBC13D1CBD6C3C62",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-heading-in-heading|PdfUA1"] = "CEBF26BE33D14F5EFC1F87B6013C6F3F9D971215AD3EE568DBC13D1CBD6C3C62",
        ["ref-heading-unnumbered|None"] = "977457C936F12EF37232F356A006305FC82F085C40755C2344EC7E8AAFE6F4D2",
        ["ref-heading-unnumbered|PdfA2b"] = "977457C936F12EF37232F356A006305FC82F085C40755C2344EC7E8AAFE6F4D2",
        ["ref-heading-unnumbered|PdfA2u"] = "977457C936F12EF37232F356A006305FC82F085C40755C2344EC7E8AAFE6F4D2",
        ["ref-heading-unnumbered|PdfA2a"] = "977457C936F12EF37232F356A006305FC82F085C40755C2344EC7E8AAFE6F4D2",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-heading-unnumbered|PdfUA1"] = "977457C936F12EF37232F356A006305FC82F085C40755C2344EC7E8AAFE6F4D2",
        ["ref-heading-unknown|None"] = "4CB99612593DCFDB714B2DFBDACC353627219810121D321837D79B2EE2B11322",
        ["ref-heading-unknown|PdfA2b"] = "4CB99612593DCFDB714B2DFBDACC353627219810121D321837D79B2EE2B11322",
        ["ref-heading-unknown|PdfA2u"] = "4CB99612593DCFDB714B2DFBDACC353627219810121D321837D79B2EE2B11322",
        ["ref-heading-unknown|PdfA2a"] = "4CB99612593DCFDB714B2DFBDACC353627219810121D321837D79B2EE2B11322",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-heading-unknown|PdfUA1"] = "4CB99612593DCFDB714B2DFBDACC353627219810121D321837D79B2EE2B11322",
        ["ref-heading-on-paragraph|None"] = "40F4AC86B87E43D7F7555B9389DD7A549B526C79A8CBFA2D8A7E843A990D1C28",
        ["ref-heading-on-paragraph|PdfA2b"] = "40F4AC86B87E43D7F7555B9389DD7A549B526C79A8CBFA2D8A7E843A990D1C28",
        ["ref-heading-on-paragraph|PdfA2u"] = "40F4AC86B87E43D7F7555B9389DD7A549B526C79A8CBFA2D8A7E843A990D1C28",
        ["ref-heading-on-paragraph|PdfA2a"] = "40F4AC86B87E43D7F7555B9389DD7A549B526C79A8CBFA2D8A7E843A990D1C28",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-heading-on-paragraph|PdfUA1"] = "40F4AC86B87E43D7F7555B9389DD7A549B526C79A8CBFA2D8A7E843A990D1C28",
        ["ref-heading-on-captioned-table|None"] = "ED145DB5317860414190E1149A6A7B319C3B10507786AFE766BDE5BAFC82A09C",
        ["ref-heading-on-captioned-table|PdfA2b"] = "ED145DB5317860414190E1149A6A7B319C3B10507786AFE766BDE5BAFC82A09C",
        ["ref-heading-on-captioned-table|PdfA2u"] = "ED145DB5317860414190E1149A6A7B319C3B10507786AFE766BDE5BAFC82A09C",
        ["ref-heading-on-captioned-table|PdfA2a"] = "ED145DB5317860414190E1149A6A7B319C3B10507786AFE766BDE5BAFC82A09C",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-heading-on-captioned-table|PdfUA1"] = "ED145DB5317860414190E1149A6A7B319C3B10507786AFE766BDE5BAFC82A09C",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["ref-page-paragraph|None"] = "F82B83A96A259531C669C24EC80D69F23DF091D35CC3541CC4893378AB194123",
        ["ref-page-paragraph|PdfA2b"] = "0BFAB7BB2381F2975BD07D5E926C2AD73E4BB025D476A7E749E9F49F8940C655",
        ["ref-page-paragraph|PdfA2u"] = "F3478F6EDBD8B6C26A17666C196222D89FA7E1CF686CDC4BFCBFCDA620698B49",
        ["ref-page-paragraph|PdfA2a"] = "903A4BF34A532F87AEA05B2BE70DA753111D06F1633A37C7BBA248F4A2F90120",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-page-paragraph|PdfUA1"] = "84907AA79BEEC3CFAC527074AEB27CB127C12973883EFDFBD83FAD88EA7BD5A6",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["ref-page-captioned-table|None"] = "3A872E75498EC7443903EEBA6F1D8E8846BF3DA1132C3FF585047F0A29AEF93A",
        ["ref-page-captioned-table|PdfA2b"] = "620CB57FCFC17364DA02A64A55427E65C55C72DB562FCC4C6CCB581919263037",
        ["ref-page-captioned-table|PdfA2u"] = "E9E4DDC44E310457F3253033EF351269AD0AD29B178B68793A434F30F35C6179",
        ["ref-page-captioned-table|PdfA2a"] = "D5ED5AD4E58C9EF09B45BF149FFB799D73F091281F79EC609707EDECF52E4112",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-page-captioned-table|PdfUA1"] = "FB76F5E203195C7A42D1ED10CE3DD550CE489C1C98AB33C0D3876A9EA0F25427",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["ref-page-captioned-image|None"] = "8972B2DD0770FEF0D18D211ED606DB822DEBD6317AC7C0869DCF7C2AD0A35F4F",
        ["ref-page-captioned-image|PdfA2b"] = "6A43B648099F4733E588AA1507EC47F1CE913DBE86461FC223F46D6C0FD00325",
        ["ref-page-captioned-image|PdfA2u"] = "2E94B85E710375833B0DDF4EDAF337665FFEE48B690DE02E538D22B8D27D8BD6",
        ["ref-page-captioned-image|PdfA2a"] = "6F0CA4703F6D156ECBC9E49F3344CF36CE01BB66E7DBEED55C5A2A9120DA31C6",
        // #550 and #587: re-recorded for a tagged link and a Figure BBox; without the box, main's value.
        ["ref-page-captioned-image|PdfUA1"] = "11C52D1FED5D78EE1BB6917FE13C79CB22B1DD98EA31B331DDF676EC27C4D3E6",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        ["ref-page-captioned-list|None"] = "0DCD9A2CBD7E5CFDD7E2B712EEAE4E1D661DA75407DA8CCD672AD4FA70848D71",
        ["ref-page-captioned-list|PdfA2b"] = "B111D34F3661173CCA6FF3CCABB77FDF3AB7A2C917E02964C60F277E9BEA72D5",
        ["ref-page-captioned-list|PdfA2u"] = "DDABC0E9EE7D46ACBCC673F061C0A0CA90AE75C5F3A2FEADA8A5FF1473D9720A",
        ["ref-page-captioned-list|PdfA2a"] = "7182A0A40E5DBD275CF1C26BBA82935043CF648CCA6D182B65ABB59A2CD9B805",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-page-captioned-list|PdfUA1"] = "9D86AE4E58C6334C491536044E0DA1E589BA59A4C8C1878A431A2E5328D68ADC",
        ["ref-page-unknown|None"] = "FA815EE9C42D9FFBED6738B69D957A3C1BB618FFD7D790BDD67A2EE362E4D0B6",
        ["ref-page-unknown|PdfA2b"] = "FA815EE9C42D9FFBED6738B69D957A3C1BB618FFD7D790BDD67A2EE362E4D0B6",
        ["ref-page-unknown|PdfA2u"] = "FA815EE9C42D9FFBED6738B69D957A3C1BB618FFD7D790BDD67A2EE362E4D0B6",
        ["ref-page-unknown|PdfA2a"] = "FA815EE9C42D9FFBED6738B69D957A3C1BB618FFD7D790BDD67A2EE362E4D0B6",
        // #550: re-recorded; the reference now saves as a tagged link.
        ["ref-page-unknown|PdfUA1"] = "FA815EE9C42D9FFBED6738B69D957A3C1BB618FFD7D790BDD67A2EE362E4D0B6",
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
    // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
    // #550 and #587: re-recorded. The PDF/UA-1 cells hold tagged links and the figures have a BBox; main's value,
    // which has the box and not the links, was 700853AA40B27F4BE299298755C01426719946842E4C6EF466EB0CF2A6CBF05F.
    private const string NumberedWithoutChapterLevelRecorded = "15EF4B6A35107A2091912450EFA732DD674154735193F24CB092ED578E4C614E";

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
