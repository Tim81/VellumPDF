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
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        // #844: re-recorded; a /Lang in printable ASCII is a plain literal.
        ["img-flow|None"] = "D21A57A1DD527AB8D8D2223308BDA3F322D5CBB6C751E171AF51BF5929733AB7",
        ["img-flow|PdfA2b"] = "89F0CFFCA55BED7F0869609315180D26A2A364FC844A43DC475118FB3860B5E7",
        ["img-flow|PdfA2u"] = "193B9F0ACC0CB5B5F7E11B8DA80D2EEF823EAC054258D3FE0A011249DDD517C9",
        ["img-flow|PdfA2a"] = "6BA33B7F025B721E1822534238472AF1BA9F839469EC5647121569019B9C096E",
        ["img-flow|PdfUA1"] = "55C5566710F06044AE2D45FD6B0A0755CD34D6DA05135D6D9651619B3753A235",
        ["tbl-before-flow|None"] = "52902605ED52699ACE552BD236298E53A8F8774E954578B592B3421E26B6FA74",
        ["tbl-before-flow|PdfA2b"] = "FB58FC963FD0D223A9B4EB7A3FEC60E2C32D195A9B60856DFEF3AD4B3A8DEBA2",
        ["tbl-before-flow|PdfA2u"] = "07B152E72E8459710A3AE5B1721ACB984BF474E27ADDC9BE424C56CD4F5B0DEE",
        ["tbl-before-flow|PdfA2a"] = "4C005CD68274E852DD58C42D9056F00353B84FAE7C0E45C6E44662A214F160AD",
        ["tbl-before-flow|PdfUA1"] = "7F1EFF48C146EA5C32A18D7A99F2D568A15B42E5C272FB7B8A9A4C96F5418193",
        ["tbl-after-flow|None"] = "EA459E6C0C9993D9F1220C662D12479869FDFA0029E17D9D85B1D329BD6F7706",
        ["tbl-after-flow|PdfA2b"] = "CD13C72C31D1DAAD124F2542DAFF4A61D8F916F93610AA61C15CAABD95C12CCB",
        ["tbl-after-flow|PdfA2u"] = "83557828EAF3F89701A6422642EF0E245AB8AFAFAFB6D1A6946688D8C524C006",
        ["tbl-after-flow|PdfA2a"] = "8CD464728A56CE2E3915479A343D509AD6B25F7998DC0E0D1C9566CE2A746272",
        ["tbl-after-flow|PdfUA1"] = "B19CF3A84A43B8D676124CFA47828D6403FA435E3F68EF48B5D2956B6DD7C8ED",
        ["list-before-flow|None"] = "92D2121E6DA3CEC1A65FDFD5FAADC3BBB79C31B529A4F809EE7A88A27F05ECCF",
        ["list-before-flow|PdfA2b"] = "76916AF9290263FF51F2613A2E3910D918B95B76A99E3AE96BAB687FFD1810B3",
        ["list-before-flow|PdfA2u"] = "831CBD9D4C6A1FA63F7A723DB2DD020A3A0F27A3B99CDCAA4D69A460C9CBF16F",
        ["list-before-flow|PdfA2a"] = "9F18945772BFD2F2ED5BB820371097A8D45D1B32594B1EA582E36848D5A68D13",
        ["list-before-flow|PdfUA1"] = "97F6EF97FE6643729E2A7E86021871F3A0DA5C8FAA4667F3359B20BC940AFF01",
        ["list-no-items|None"] = "A5529930FA5B42575296C0816D2758C73A5CA96350E9CD38BC5EC2F80029C1AE",
        ["list-no-items|PdfA2b"] = "A8185B0DA5745F7D3E70D5DEC7191D7675BBD688D7CD65208CF1C8226DAEE746",
        ["list-no-items|PdfA2u"] = "35AB6684C85DB47FCA52F745D93A7D44B2A04789108216EEC3C09731887BE0FF",
        ["list-no-items|PdfA2a"] = "FB91A2E400738223699B2D4DB979D94BC0222210C086639F713C8EABD9B4A854",
        ["list-no-items|PdfUA1"] = "2D958C560409E6E4B6AC8D823AC595E3F7A8B9B18EBD05A52B359B0094677450",
        ["tbl-before-split|None"] = "F00B5301A42FF1D3132902A18E18BB02B385EB4914A6F3B420A2C7D0F9FF183C",
        ["tbl-before-split|PdfA2b"] = "56A5EFF9EB61315C9697BE26D45CB60D049A39B63E5F39A8E8CF417FE07A706D",
        ["tbl-before-split|PdfA2u"] = "C1589F5C6498BFE3FD81AB63673E4A8646BB0064FAAA67BA32FE462A7194CA68",
        ["tbl-before-split|PdfA2a"] = "DDBDC7ED9A9E7ADDFB3BA40F083EBB8BBFDF9DEEC7A828AD598CA037CBF2071F",
        ["tbl-before-split|PdfUA1"] = "E344E1F5BCD830D7C189E4D4C223920994D762F22E00E1E2532ACA09F5891F74",
        ["tbl-after-split|None"] = "2AD5428B0E23351060D107AE4D554F340FE66859D0EB90F060418E58DBE49169",
        ["tbl-after-split|PdfA2b"] = "2492E45DC54656FF36F24D25DA7ABE336684312B4F0F6BD382AC8E3F13B1F370",
        ["tbl-after-split|PdfA2u"] = "A3C347FFB53CFCEAD567CD910EE7BAF5A47D2D40D520A6B7E9E088A50B3762AD",
        ["tbl-after-split|PdfA2a"] = "0D3FC1B9D70A8A655F9EA179C5858758DE2A0E1DDEF32151EBEFABE5B87CCAFF",
        ["tbl-after-split|PdfUA1"] = "A9D439EA6222E56352E5B5469EB727CA0DB7FA0AEA6EF9262642CD16C28406F6",
        ["list-split|None"] = "01DFF5D64F39E786DD2972740D1A3FFA306736E6F6F063C7238D8D27D00348EB",
        ["list-split|PdfA2b"] = "152EA21A7C8628C5C84FCE06A1C0ED90C753C918D74FF8F8DD731EB51F524CDA",
        ["list-split|PdfA2u"] = "F9A1557303C6E5CC08EE659CA4BED4CE6D3269BBE33D082038A8FDE11F67506D",
        ["list-split|PdfA2a"] = "2FE147648BCA7BB010FFB013E0CF62709A23B42C156ECD31F7F77865DF31458B",
        ["list-split|PdfUA1"] = "85358F4F188EB12B496F1DCB06B38DCFD80A92BD4D7D3F847F69BFA0D62B9531",
        ["img-in-block|None"] = "C97604239D348387617DEEA7DA036E2B7D07FB85C3C0676AE90906B2B9F2629B",
        ["img-in-block|PdfA2b"] = "A68B55EBB1135C15752222B261D4340B543BB628E048A0BFE695B3FC58FB6393",
        ["img-in-block|PdfA2u"] = "05EA42138E801EE603C0D252170E973D600CB67017434CB9C50A9A751427331C",
        ["img-in-block|PdfA2a"] = "BE7F7C94C0E331DCD2E3E62F1B5B9E65FFD56B575E9BA30BAD3AB50603D3EF9B",
        ["img-in-block|PdfUA1"] = "EA6AF00AC151D35C6700250624699EEB57C734CFD8D6FDBABDE54720861B33D2",
        ["img-in-artifact-block|None"] = "F4D33486981A09A8B891D51880CE9984D89741F06804896CC72912674373AFBC",
        ["img-in-artifact-block|PdfA2b"] = "A68B55EBB1135C15752222B261D4340B543BB628E048A0BFE695B3FC58FB6393",
        ["img-in-artifact-block|PdfA2u"] = "05EA42138E801EE603C0D252170E973D600CB67017434CB9C50A9A751427331C",
        ["img-in-artifact-block|PdfA2a"] = "F21C34A8881AFB72A6CE95D39F7B4201B7B1AB7841E160B121A716CB47D52286",
        ["img-in-artifact-block|PdfUA1"] = "1A2D0182992D91459B563B95FB617AA6E1DF06AE48743687E319DC68F4C570D1",
        ["tbl-before-renderer|None"] = "52902605ED52699ACE552BD236298E53A8F8774E954578B592B3421E26B6FA74",
        ["tbl-before-renderer|PdfA2b"] = "FB58FC963FD0D223A9B4EB7A3FEC60E2C32D195A9B60856DFEF3AD4B3A8DEBA2",
        ["tbl-before-renderer|PdfA2u"] = "07B152E72E8459710A3AE5B1721ACB984BF474E27ADDC9BE424C56CD4F5B0DEE",
        ["tbl-before-renderer|PdfA2a"] = "4C005CD68274E852DD58C42D9056F00353B84FAE7C0E45C6E44662A214F160AD",
        ["tbl-before-renderer|PdfUA1"] = "7F1EFF48C146EA5C32A18D7A99F2D568A15B42E5C272FB7B8A9A4C96F5418193",
        ["tbl-after-renderer|None"] = "EA459E6C0C9993D9F1220C662D12479869FDFA0029E17D9D85B1D329BD6F7706",
        ["tbl-after-renderer|PdfA2b"] = "CD13C72C31D1DAAD124F2542DAFF4A61D8F916F93610AA61C15CAABD95C12CCB",
        ["tbl-after-renderer|PdfA2u"] = "83557828EAF3F89701A6422642EF0E245AB8AFAFAFB6D1A6946688D8C524C006",
        ["tbl-after-renderer|PdfA2a"] = "8CD464728A56CE2E3915479A343D509AD6B25F7998DC0E0D1C9566CE2A746272",
        ["tbl-after-renderer|PdfUA1"] = "B19CF3A84A43B8D676124CFA47828D6403FA435E3F68EF48B5D2956B6DD7C8ED",
        ["list-renderer|None"] = "92D2121E6DA3CEC1A65FDFD5FAADC3BBB79C31B529A4F809EE7A88A27F05ECCF",
        ["list-renderer|PdfA2b"] = "76916AF9290263FF51F2613A2E3910D918B95B76A99E3AE96BAB687FFD1810B3",
        ["list-renderer|PdfA2u"] = "831CBD9D4C6A1FA63F7A723DB2DD020A3A0F27A3B99CDCAA4D69A460C9CBF16F",
        ["list-renderer|PdfA2a"] = "9F18945772BFD2F2ED5BB820371097A8D45D1B32594B1EA582E36848D5A68D13",
        ["list-renderer|PdfUA1"] = "97F6EF97FE6643729E2A7E86021871F3A0DA5C8FAA4667F3359B20BC940AFF01",
        ["img-renderer|None"] = "D21A57A1DD527AB8D8D2223308BDA3F322D5CBB6C751E171AF51BF5929733AB7",
        ["img-renderer|PdfA2b"] = "89F0CFFCA55BED7F0869609315180D26A2A364FC844A43DC475118FB3860B5E7",
        ["img-renderer|PdfA2u"] = "193B9F0ACC0CB5B5F7E11B8DA80D2EEF823EAC054258D3FE0A011249DDD517C9",
        ["img-renderer|PdfA2a"] = "6BA33B7F025B721E1822534238472AF1BA9F839469EC5647121569019B9C096E",
        ["img-renderer|PdfUA1"] = "55C5566710F06044AE2D45FD6B0A0755CD34D6DA05135D6D9651619B3753A235",
        ["tbl-before-start2|None"] = "D733823409B945D0D622164DF5E776ABE75B6A98E940FC02ACA36DF33ABAD8F7",
        ["tbl-before-start2|PdfA2b"] = "0450B474785E34E7A766F3A8F0621DB17CC22AF6B1BD04D982F1432738850F35",
        ["tbl-before-start2|PdfA2u"] = "DCFB95BC20E8EBDCECBC1B07171B61E98DC26C5E9FD5FA4341C13FABE282F579",
        ["tbl-before-start2|PdfA2a"] = "099FDD2A45FA3594C99F415D0321428943D39BC5E2A725943C29141A6844F72D",
        ["tbl-before-start2|PdfUA1"] = "0535CFBB48955A8773F07645E3E5FDA5CA396245DEE2EF2039D277BA6381EAA7",
        ["tbl-after-start2|None"] = "70C5011ED06714C76F8AD3C635AA39084A98317552835D66C2B55AEA5F8825D2",
        ["tbl-after-start2|PdfA2b"] = "EBAE99AD11F17C4D375D6951EBA241722BEC81B0E61A2ED054FD778CEB8E20E8",
        ["tbl-after-start2|PdfA2u"] = "1F50A192A32E0CFF96EFC0D6F329AEA9D496834155832C7A534A941491E5D6CC",
        ["tbl-after-start2|PdfA2a"] = "40E3A9E7603F57159A977AA01D1260DF54E44E4171254DC95534C015298DADF7",
        ["tbl-after-start2|PdfUA1"] = "49BE0C15AECA76719BEA530A22CE55608053B023F31EDFF498D693D547910020",
        ["list-start2|None"] = "A18FC736247C81BA17FBA63ED62DA92B6C6FD14D4D1F479FF9ED02D1F072264E",
        ["list-start2|PdfA2b"] = "B59E03B13B4BDBED87A8294A6013B168E788767D700C072E7D7DE71F2F5D937C",
        ["list-start2|PdfA2u"] = "00E747E20D3DC5AFEA8BEF48A691A49BF9D8158174DECD5321E779E27BAD49BA",
        ["list-start2|PdfA2a"] = "93AAA403C97F7BBBE5E5F08A5FCCCB2A14AA25770FEE7E59D788558A9774499D",
        ["list-start2|PdfUA1"] = "0936918CD170C18B69BAF6A765349C29D25FE898AF718D386BA0941200FA8E3A",
        ["tbl-before-handsplit|None"] = "32A47A6128A2FD0498B1A05A5F6B283976FBE898F3E408F6A204399EBB23DD4E",
        ["tbl-before-handsplit|PdfA2b"] = "D64FE6A193BCEDABFA2512FAB39C104A06EA2191343ADCA7443B2D8026CC37D9",
        ["tbl-before-handsplit|PdfA2u"] = "E7BBEFDA3726F37C17B9C2C23E0983B2F61A3133FD074A200395776312059EA0",
        ["tbl-before-handsplit|PdfA2a"] = "0D67C0BB3A1F22D7415ED5781839316AB7EB83B5C8D5320E8B8957ACD164C58E",
        ["tbl-before-handsplit|PdfUA1"] = "CE9CEDEE2C7F911622FAFAEBB168F765163A8476A20E86E91131D1257F14B653",
        ["tbl-after-handsplit|None"] = "E7D1DFE3A6D291E51A21E26F01D3F299793DF4D15C3A12F200F634A3A80AE76A",
        ["tbl-after-handsplit|PdfA2b"] = "504AD5D22EFC45FABD2419A09C96A1EEC9785332E3C549CA83EAF6E2FFFA99F9",
        ["tbl-after-handsplit|PdfA2u"] = "503DA8306B343098D9F80C053FDA4E7B4634360D78D9E2433FE7A5C190B4E107",
        ["tbl-after-handsplit|PdfA2a"] = "592AB49EDF5AC1B8F477807754D398B1C0C4230D339F4FFD245DC8A580D04DD7",
        ["tbl-after-handsplit|PdfUA1"] = "89D9A3B68B92FE3B6FDEBEF4103E289B2BC7E6684D5BB597CE805B480E5D5A80",
        ["list-handsplit|None"] = "ACAF266C9C580BD11BC986DF92B4416CCA1B1938A52E7C183D3507045DC2BB95",
        ["list-handsplit|PdfA2b"] = "3DDE3DA088CB8AC6E40DDBA270BB95B2170B5FEE84652A77EF4D1BCE80E715B4",
        ["list-handsplit|PdfA2u"] = "33651C172BB99C661A62D32A70E0E4C841B33F1794AAFDC024D44A3D08760F2E",
        ["list-handsplit|PdfA2a"] = "53834AE7AB5A1348DFEFCF0BC2058B6267BC576A81048F54F69C1638AD022593",
        ["list-handsplit|PdfUA1"] = "7B6412ACB1C608ED36409C300AC63A78B46F78AC572A248402C80F525207FA91",
        ["img-null-style|None"] = "D21A57A1DD527AB8D8D2223308BDA3F322D5CBB6C751E171AF51BF5929733AB7",
        ["img-null-style|PdfA2b"] = "89F0CFFCA55BED7F0869609315180D26A2A364FC844A43DC475118FB3860B5E7",
        ["img-null-style|PdfA2u"] = "193B9F0ACC0CB5B5F7E11B8DA80D2EEF823EAC054258D3FE0A011249DDD517C9",
        ["img-null-style|PdfA2a"] = "6BA33B7F025B721E1822534238472AF1BA9F839469EC5647121569019B9C096E",
        ["img-null-style|PdfUA1"] = "55C5566710F06044AE2D45FD6B0A0755CD34D6DA05135D6D9651619B3753A235",
        ["tbl-null-style|None"] = "52902605ED52699ACE552BD236298E53A8F8774E954578B592B3421E26B6FA74",
        ["tbl-null-style|PdfA2b"] = "FB58FC963FD0D223A9B4EB7A3FEC60E2C32D195A9B60856DFEF3AD4B3A8DEBA2",
        ["tbl-null-style|PdfA2u"] = "07B152E72E8459710A3AE5B1721ACB984BF474E27ADDC9BE424C56CD4F5B0DEE",
        ["tbl-null-style|PdfA2a"] = "4C005CD68274E852DD58C42D9056F00353B84FAE7C0E45C6E44662A214F160AD",
        ["tbl-null-style|PdfUA1"] = "7F1EFF48C146EA5C32A18D7A99F2D568A15B42E5C272FB7B8A9A4C96F5418193",
        ["list-null-style|None"] = "92D2121E6DA3CEC1A65FDFD5FAADC3BBB79C31B529A4F809EE7A88A27F05ECCF",
        ["list-null-style|PdfA2b"] = "76916AF9290263FF51F2613A2E3910D918B95B76A99E3AE96BAB687FFD1810B3",
        ["list-null-style|PdfA2u"] = "831CBD9D4C6A1FA63F7A723DB2DD020A3A0F27A3B99CDCAA4D69A460C9CBF16F",
        ["list-null-style|PdfA2a"] = "9F18945772BFD2F2ED5BB820371097A8D45D1B32594B1EA582E36848D5A68D13",
        ["list-null-style|PdfUA1"] = "97F6EF97FE6643729E2A7E86021871F3A0DA5C8FAA4667F3359B20BC940AFF01",
        ["artifact-block-twice|None"] = "C3165BDB7F7C81BD8CFC55402511EC81C891788CAA6CDE449B8F822C07629A4C",
        ["artifact-block-twice|PdfA2b"] = "C5A992122CC1F72C384D433FE9FC50027EF14FB4E25A87F98499DE995F5EEE12",
        ["artifact-block-twice|PdfA2u"] = "F55784DDE879EB93DB1B313CB8ECD74FE33602B41B996B4EA5C9615E2DFA9009",
        ["artifact-block-twice|PdfA2a"] = "16EAACAFF79AD0C9ABBCAC831203B98ABB72E3AC08FD359FB658756FC74CE0D5",
        ["artifact-block-twice|PdfUA1"] = "8DA94DA5A1A7B12CF0948F0955AED95F41ABCBB09386D8E796CBE5A53CF91493",
        ["tbl-twice|None"] = "8F6518AA968A3CAF93982EC98765E8961142490B56024C56B3222FBDFEB754D3",
        ["tbl-twice|PdfA2b"] = "27082DAF9A6742407C38856EB97E4DEAF27932BDE0BD7D2F67AF48C46208073E",
        ["tbl-twice|PdfA2u"] = "F8ACBCD657D41ECD92752BB0CF465B692A8880CCBBE3A408C0FDA986C59D6908",
        ["tbl-twice|PdfA2a"] = "AAF39B923B101A66E57A07ABAE64059AF2CA2108130BF8833543952B1ADD83F5",
        ["tbl-twice|PdfUA1"] = "3FFBC6CB96E9C755E532146382F3D39EC893784019BC44E7A54390B1E3257917",
        ["img-twice|None"] = "C0A9765145E102B62E8144EFF53BD880815D10EA2750906111850C3CC7876FB3",
        ["img-twice|PdfA2b"] = "7431F136F456BD74C21F967D6314EC81A4747A40BA3A3CE3A9CD6D1FB1B2585A",
        ["img-twice|PdfA2u"] = "E41E6CC794DAA62A250CB1B90C29D9F271567CC9E663C651A3C0FE099EE8C7A0",
        ["img-twice|PdfA2a"] = "6666AF1FEF032AB7ED52E06535C056FF8BF3A06930AB2F65E65FA5E410D5487A",
        ["img-twice|PdfUA1"] = "336A6BB83379597514ACEB859735C1D0AB9251CEB73789997F2518C7EA3E2CC5",
        ["one-caption-image-and-table|None"] = "2D17F0760ADAE4A8D88260386192CD9A43D9D1C47860022D0C9BAC636313CFBD",
        ["one-caption-image-and-table|PdfA2b"] = "DD0CD8AEA235CCF150BE55E6F82BC83994455E3CE99D3B4E2A0D4D0C4E7DDC51",
        ["one-caption-image-and-table|PdfA2u"] = "B7DE3E8DD50E0F163C7ED2FDBB8A657714F69C23152D8B75BAE795EA42943F91",
        ["one-caption-image-and-table|PdfA2a"] = "033F33884770B9489D9B935866CA5BA6C9E2F06F4F58A437D153BB1012833625",
        ["one-caption-image-and-table|PdfUA1"] = "F5ACB8EFF1422AB4F1849BA809336FFBC1606FD2915E1775815D82C88EA9788B",
        ["one-caption-two-tables|None"] = "8F6518AA968A3CAF93982EC98765E8961142490B56024C56B3222FBDFEB754D3",
        ["one-caption-two-tables|PdfA2b"] = "27082DAF9A6742407C38856EB97E4DEAF27932BDE0BD7D2F67AF48C46208073E",
        ["one-caption-two-tables|PdfA2u"] = "F8ACBCD657D41ECD92752BB0CF465B692A8880CCBBE3A408C0FDA986C59D6908",
        ["one-caption-two-tables|PdfA2a"] = "AAF39B923B101A66E57A07ABAE64059AF2CA2108130BF8833543952B1ADD83F5",
        ["one-caption-two-tables|PdfUA1"] = "3FFBC6CB96E9C755E532146382F3D39EC893784019BC44E7A54390B1E3257917",
        ["img-flow-and-artifact-block|None"] = "A0A4EE305DC8B2F5149BF832CE623E62788320E23F6E953A2EACD943A2874A37",
        ["img-flow-and-artifact-block|PdfA2b"] = "322549861CB4680934E073FE03A0BB9C811D2F68343BE3742A0CEDA81EBBDC60",
        ["img-flow-and-artifact-block|PdfA2u"] = "56F27A0FE8632531151674C7A6A0A32C80A9EBA90EB9A314B617AC1DDF3E4D72",
        ["img-flow-and-artifact-block|PdfA2a"] = "5BE366190BAED900CFB5B7D498F03D4A3AA99530E952E44D2EE185B1C53A1EFD",
        ["img-flow-and-artifact-block|PdfUA1"] = "71561D89FB86B45A7A3144B4BAC5E6E0C50B1026ACD2AD6308F726C482D9B90D",
        ["caption-run-anchor|None"] = "A486DDA301E06EB111F53B50F85AB3BF72218422DB3C7C53BE509FE0511EC22D",
        ["caption-run-anchor|PdfA2b"] = "61A3D67A9F376C5CD06095CFACE96904853761A0F20BFB00DF6AEBA563D4E012",
        ["caption-run-anchor|PdfA2u"] = "BB6C98697F811D2B297A0AC3CB5F3FFD24B835B80ACA56D725F7594E966938B7",
        ["caption-run-anchor|PdfA2a"] = "FC6DA8903A899E60B3E1BB776AF9E29D88F600E606DBC72BCDF9B65C3148CF05",
        ["caption-run-anchor|PdfUA1"] = "29CB660765AC54B6EABB9CF1AD1DA8F76B0B94B13AD82BCF040682DB724D64C0",
        ["caption-page-reference|None"] = "84748DF926ACA51D5249489AD417756B375CEBEA2ED24A51547F8FFA3027CC95",
        ["caption-page-reference|PdfA2b"] = "18924AFB7FB5E8A8BC0F198FA923CBBD42B0B4F20B1ED38F25B5803722F119CA",
        ["caption-page-reference|PdfA2u"] = "69B349C337A70A2074BDD2A4FF1F7976F483BDE0D22443B0B0760811C7FDC43A",
        ["caption-page-reference|PdfA2a"] = "B164D85F4F612E60CFF3E5A08816D595A6B9CF2CA18A80322916436576F170ED",
        ["caption-page-reference|PdfUA1"] = "C2C464C02CE267119E5A589DDBF0007778CED2C632099B79B3CFCCE30B90F71B",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        // #844: re-recorded; a /Lang in printable ASCII is a plain literal.
        ["caption-heading-reference|None"] = "37EAA83585CE11EB90B2E1B5F5FF34FC76E892EB86B5739C253FA2C0F1987C64",
        ["caption-heading-reference|PdfA2b"] = "24DDF01BEDDC166F752DC300C0FE2EB653CAC7A86B2AE003A69A43A8275B5FE1",
        ["caption-heading-reference|PdfA2u"] = "83E77774CE9F716F9175D19950CDFA8B19B082E5B3BAD2ECE7F7D547F0798EFB",
        ["caption-heading-reference|PdfA2a"] = "67FB05C7EBFFBCD94013042F8B231CF5D15902C9C44896286BE879CE7BFCF640",
        ["caption-heading-reference|PdfUA1"] = "33FC087057E311CECF2C9C8831BE8AE43D6430DC08DE1399E142738005DC1E0A",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        // #844: re-recorded; a /Lang in printable ASCII is a plain literal.
        ["tbl-before-wrapper|None"] = "52902605ED52699ACE552BD236298E53A8F8774E954578B592B3421E26B6FA74",
        ["tbl-before-wrapper|PdfA2b"] = "FB58FC963FD0D223A9B4EB7A3FEC60E2C32D195A9B60856DFEF3AD4B3A8DEBA2",
        ["tbl-before-wrapper|PdfA2u"] = "07B152E72E8459710A3AE5B1721ACB984BF474E27ADDC9BE424C56CD4F5B0DEE",
        ["tbl-before-wrapper|PdfA2a"] = "4C005CD68274E852DD58C42D9056F00353B84FAE7C0E45C6E44662A214F160AD",
        ["tbl-before-wrapper|PdfUA1"] = "7F1EFF48C146EA5C32A18D7A99F2D568A15B42E5C272FB7B8A9A4C96F5418193",
        ["tbl-in-flow-and-wrapper|None"] = "8F6518AA968A3CAF93982EC98765E8961142490B56024C56B3222FBDFEB754D3",
        ["tbl-in-flow-and-wrapper|PdfA2b"] = "27082DAF9A6742407C38856EB97E4DEAF27932BDE0BD7D2F67AF48C46208073E",
        ["tbl-in-flow-and-wrapper|PdfA2u"] = "F8ACBCD657D41ECD92752BB0CF465B692A8880CCBBE3A408C0FDA986C59D6908",
        ["tbl-in-flow-and-wrapper|PdfA2a"] = "AAF39B923B101A66E57A07ABAE64059AF2CA2108130BF8833543952B1ADD83F5",
        ["tbl-in-flow-and-wrapper|PdfUA1"] = "3FFBC6CB96E9C755E532146382F3D39EC893784019BC44E7A54390B1E3257917",
        ["ref-heading-paragraph|None"] = "DAFD23E663193472A9163C0462236C009F2B763C4E42D562D3D245CD1E08CE47",
        ["ref-heading-paragraph|PdfA2b"] = "840C0DD89CB313495362D53F225F56B4A50517455583876AD42AE6419202E84B",
        ["ref-heading-paragraph|PdfA2u"] = "F262551CC96A5BD9FD257FF5DB1A986ED132D87E545E87824A48511095988D4B",
        ["ref-heading-paragraph|PdfA2a"] = "888A38E49B9A817B9A9CD5AB29AC5165279CE3729B9ECCA066EA5E26E7C9CACF",
        ["ref-heading-paragraph|PdfUA1"] = "A8D497C19ECD89870B55D2B6DDD66B3F4A952817C375D3195A84D2D2A03EDAE5",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        // #844: re-recorded; a /Lang in printable ASCII is a plain literal.
        ["ref-heading-title|None"] = "2D3829DAC07D466604EDCE0DA0430D56F2431AE2050E8B1B24232A99AEAE872B",
        ["ref-heading-title|PdfA2b"] = "48DD912ABCE176D6DE396CAC872676EBDB51439AA6AB624A78B98F97A8B0E66C",
        ["ref-heading-title|PdfA2u"] = "9E0D8E920D0CEEC0E408B5429C5EB7EBA034754C18668E80DE42AE8F64C78F2C",
        ["ref-heading-title|PdfA2a"] = "8E5DE292A023786A36D4270A407626FA9F8FF6E50FE7493A590D0499ACFF7627",
        ["ref-heading-title|PdfUA1"] = "A8D497C19ECD89870B55D2B6DDD66B3F4A952817C375D3195A84D2D2A03EDAE5",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        // #844: re-recorded; a /Lang in printable ASCII is a plain literal.
        ["ref-heading-table-cell|None"] = "7D169D146C3962D3219144A7A82773E5395DC35102805CB55F3339E0C91AEF0D",
        ["ref-heading-table-cell|PdfA2b"] = "6F163E189371CFAA6BAAB6225C709FF227F881287D1B639150BACCD6B083E7D8",
        ["ref-heading-table-cell|PdfA2u"] = "866A0AC229017D9B5261EDA7E971833245CAC3F5AE56A350DAAD27E6A0154728",
        ["ref-heading-table-cell|PdfA2a"] = "B9AF7FDAC7D493D6B7AD1E7FAE2740204BE41D0B945BEDB65F55CF89AF070829",
        ["ref-heading-table-cell|PdfUA1"] = "7DD0AE81F41E4DA7686C6B494BA7FFE0B92A17AD25F1748C359B07003ADD3E56",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        // #844: re-recorded; a /Lang in printable ASCII is a plain literal.
        ["ref-heading-list-item|None"] = "3D079BD1742E2C96C66973B9E0A808E05C1B41F6AC46DB43E2B4216BC0348A75",
        ["ref-heading-list-item|PdfA2b"] = "45BFDBEC27A99D7089A147E9C053903CE677A9D28CFE322BED1F6A3038BB80B7",
        ["ref-heading-list-item|PdfA2u"] = "819F63BA854B4793E91F8711ABE5748CF9EF643A44E1F084D80193876B90F278",
        ["ref-heading-list-item|PdfA2a"] = "DD7A6A0EB36B5802F680D4E8876CB926C6B598BC32B71D730917DABA7B7AEE01",
        ["ref-heading-list-item|PdfUA1"] = "D211DB1FA09F59BF9614A319167463E28A6A5E33915BF07AC16C0F40ABC1B0C4",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        // #844: re-recorded; a /Lang in printable ASCII is a plain literal.
        ["ref-heading-in-block|None"] = "250E0F9FF7C7FC4492880B3139F9A2745EDD63BD863F36FF65F42060ABB7FC38",
        ["ref-heading-in-block|PdfA2b"] = "BB0F1EFEBEEE9D0980164CA31A4D95004BBF52FB5CCD416C059FAFBCED0A8E56",
        ["ref-heading-in-block|PdfA2u"] = "75FADD7FED4BC4D1E5F158F5BB54B143FE0E5D9D24C4F3E2B16F27B08B75D434",
        ["ref-heading-in-block|PdfA2a"] = "6AF16B4FD3FF6FA66ED3251F890DDE355846D6E2283F1836335733DC41181CEB",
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
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        // #844: re-recorded; a /Lang in printable ASCII is a plain literal.
        ["ref-page-paragraph|None"] = "746F12F6AB142D4FEF276EB0D5F8B7A8E8F7155505FF3323516871FCEEAD5B77",
        ["ref-page-paragraph|PdfA2b"] = "E564CC1B9B1EF5CA34586B197D9DF8BFB63FB8DE392FE360A9AF19B0BF9BD248",
        ["ref-page-paragraph|PdfA2u"] = "FAC2BFC350F0001BB8D9D8D2A23AB79D66D8908BF449DED2F558482B822DBAA0",
        ["ref-page-paragraph|PdfA2a"] = "E97BE95EB1170C4A6218A7BC4EF1DCB3589C7B3CB2D98B6DE04F28DEDC2C8893",
        ["ref-page-paragraph|PdfUA1"] = "D3B691135BD742862667AE4A798FBA782289A9524DF5FD871A127BA05D8FAD4B",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        // #844: re-recorded; a /Lang in printable ASCII is a plain literal.
        ["ref-page-captioned-table|None"] = "A1EB451C359033D4B1F783DB948DFFA0458CDA828DDCD3547F2B59E939D86C3A",
        ["ref-page-captioned-table|PdfA2b"] = "498B624956B783A1DC00D4981157E2DEC5681EE8DDD0FDF6212910AACBA61F64",
        ["ref-page-captioned-table|PdfA2u"] = "458C61B2FDCCC566A284B930B1087559F718A5AC034DE20C2A217A52947BEE04",
        ["ref-page-captioned-table|PdfA2a"] = "E9ECCFDE0684D7311096094CA10A37AA6BD8D9D03151DE9F6E9E1810FD6BE750",
        ["ref-page-captioned-table|PdfUA1"] = "2531ECE0D943900E57967B6CC26132E2BC515E7CD65A41402A5D8C22D3AB63A1",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        // #844: re-recorded; a /Lang in printable ASCII is a plain literal.
        ["ref-page-captioned-image|None"] = "C8B4CF53D1C3515097E30E0BD0E316687388A984D13CD3CCD91513128AAEFD63",
        ["ref-page-captioned-image|PdfA2b"] = "F265B0AE6C307BF456929D11A8D864C9460FBC2336A60F277618DA9702EAF4E3",
        ["ref-page-captioned-image|PdfA2u"] = "E2B33233C3B7CA8E3F523FF5CD830EFEF4B695C3E43C8D4B4E07AC49F565C826",
        ["ref-page-captioned-image|PdfA2a"] = "CA7D7054898D5047FC0F01487F2F43284C4170731207DF27D60D53F51BC095A3",
        ["ref-page-captioned-image|PdfUA1"] = "42C79E9CC109109BA31925E689B099365B0D5084DAD18716E1781761D38289EF",
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        // #844: re-recorded; a /Lang in printable ASCII is a plain literal.
        ["ref-page-captioned-list|None"] = "037AF05109B72F9DA71066EEE776D41A43A4B32A752244EA762470EAD220AE1A",
        ["ref-page-captioned-list|PdfA2b"] = "888338905CA34CF86170EAF4565B7616770ECEB10123B148E866E9C4F7A40FBD",
        ["ref-page-captioned-list|PdfA2u"] = "9CB9B7D8BFD6DC4B185D309BE1B791ABE09B08CF373F26A49EBC30B07ED0ACD9",
        ["ref-page-captioned-list|PdfA2a"] = "2AB59A96B306C1F7002FBBAC2A146B691465E23C627F0DBEB5585CEE33C67222",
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
    // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
    // #844: re-recorded; a /Lang in printable ASCII is a plain literal.
    private const string NumberedWithoutChapterLevelRecorded = "07E60B5A965105D46035E39FCD0731BC379AB9865D2554E25AA97801CC0121D6";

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
