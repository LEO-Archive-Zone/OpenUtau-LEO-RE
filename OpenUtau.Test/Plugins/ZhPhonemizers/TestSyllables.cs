using OpenUtau.Plugin.JaToZh;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace OpenUtau.Plugin.ZhPhonemizers.Tests {
    /// <summary>
    /// A made-up set of pinyin syllables like a typical Mandarin CVVC voicebank: standard Mandarin only, so
    /// it lacks kei / tei / sei / nia / mia / bia / pia / lia / bong (as real voicebanks do).
    /// </summary>
    static class TestSyllables {
        public static readonly HashSet<string> All = new(@"
            a ai an ang ao o ou e eh ei en eng er yi wu yu ya yo you yan yang yao ye yin ying yong wa wo wai wan wang wei wen
            ba bai ban bang bao bo bei ben beng bi bian biao bie bin bing bu
            pa pai pan pang pao po pei pen peng pi pian piao pie pin ping pu
            ma mai man mang mao me mo mei men meng mi mian miao mie min ming miu mu
            fa fan fang fo fei fen feng fu
            da dai dan dang dao de dei den deng di dian diao die ding diu dong dou du duan dui dun duo
            ta tai tan tang tao te teng ti tian tiao tie ting tong tou tu tuan tui tun tuo
            na nai nan nang nao ne nei nen neng ni nian niang niao nie nin ning niu nong nu nuan nuo
            la lai lan lang lao le lei leng li lian liang liao lie lin ling liu long lou lu luan lun luo
            ga gai gan gang gao ge gei gen geng gong gou gu gua guai guan guang gui gun guo
            ka kai kan kang kao ke ken keng kong kou ku kua kuai kuan kuang kui kun kuo
            ha hai han hang hao he hei hen heng hong hou hu hua huai huan huang hui hun huo
            ji jia jian jiang jiao jie jin jing jiong jiu ju juan jue jun
            qi qia qian qiang qiao qie qin qing qiong qiu qu quan que qun
            xi xia xian xiang xiao xie xin xing xiong xiu xu xuan xue xun
            zha zhai zhan zhang zhao zhe zhei zhen zheng zhi zhong zhou zhu zhua
            cha chai chan chang chao che chen cheng chi chong chou chu
            sha shai shan shang shao she shei shen sheng shi shou shu
            ra ran rang rao re ren reng ri rong rou ru
            za zai zan zang zao ze zei zen zeng zi zong zou zu zuo
            ca cai can cang cao ce cen ceng ci cong cou cu cuo
            sa sai san sang sao se sen seng si song sou su suo
        ".Split((char[]?)null, System.StringSplitOptions.RemoveEmptyEntries));

        static readonly Regex Initial = new("^(zh|ch|sh|[bpmfdtnlgkhjqxrzcsyw])");

        /// <summary>The consonant a voicebank's presamp.ini would give the syllable ("" if none).</summary>
        public static string ConsonantOf(string s) {
            var m = Initial.Match(s);
            return m.Success && m.Length < s.Length ? m.Value : "";
        }

        /// <summary>The vowel group (what's left after the consonant).</summary>
        public static string VowelOf(string s) => s[ConsonantOf(s).Length..];

        public static IEnumerable<string> Vowels => All.Select(VowelOf).Distinct();
        public static IEnumerable<string> Consonants => All.Select(ConsonantOf).Where(c => c != "").Distinct();
    }
}
