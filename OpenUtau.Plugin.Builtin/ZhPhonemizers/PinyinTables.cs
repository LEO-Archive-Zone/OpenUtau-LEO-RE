using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace OpenUtau.Plugin.ZhPhonemizers {
    /// <summary>
    /// Built-in pinyin facts, so voicebanks without a presamp.ini (most VCV and CV ones) still work.
    /// </summary>
    static class PinyinTables {
        static readonly Regex InitialRegex = new("^(zh|ch|sh|[bpmfdtnlgkhjqxrzcsyw])");

        /// <summary>The consonant a syllable starts with ("zh", "k"...), or "" for vowel-only syllables.</summary>
        public static string Initial(string syllable) {
            var m = InitialRegex.Match(syllable);
            return m.Success && m.Length < syllable.Length ? m.Value : "";
        }

        /// <summary>
        /// VCV "tail" of a syllable: the sound the next VCV sample starts from ("kang" → "ang", so the next
        /// sample is "ang ke"). Tsuro (樗儿) style Chinese VCV, the same table as OpenUtau's built-in
        /// ZH VCV phonemizer by 樗儿. Syllables not listed use themselves (vowel-only syllables like "eh").
        /// </summary>
        public static string VcvTail(string syllable) => VcvTails.TryGetValue(syllable, out var tail) ? tail : syllable;

        static readonly Dictionary<string, string> VcvTails = new[] {
            "a=a,ba,pa,ma,fa,da,ta,na,la,ga,ka,ha,zha,cha,sha,za,ca,sa,ya,lia,jia,qia,xia,wa,gua,kua,hua,zhua,shua,dia",
            "ang=ang,bang,pang,mang,fang,dang,tang,nang,lang,gang,kang,hang,zhang,chang,shang,rang,zang,cang,sang,yang,liang,jiang,qiang,xiang,wang,guang,kuang,huang,zhuang,chuang,shuang,niang",
            "ao=ao,bao,pao,mao,dao,tao,nao,lao,gao,kao,hao,zhao,chao,shao,rao,zao,cao,sao,yao,biao,piao,miao,diao,tiao,niao,liao,jiao,qiao,xiao",
            "ai=ai,bai,pai,mai,dai,tai,nai,lai,gai,kai,hai,zhai,chai,shai,zai,cai,sai,wai,guai,kuai,huai,zhuai,chuai,shuai",
            "an=an,ban,pan,man,fan,dan,tan,nan,lan,gan,kan,han,zhan,chan,shan,ran,zan,can,san,wan,duan,tuan,nuan,luan,guan,kuan,huan,zhuan,chuan,shuan,ruan,zuan,cuan,suan",
            "o=o,bo,po,mo,fo,wo,yo,duo,tuo,nuo,luo,guo,kuo,huo,zhuo,chuo,shuo,ruo,zuo,cuo,suo",
            "ong=ong,dong,tong,nong,long,gong,kong,hong,zhong,chong,rong,zong,cong,song,yong,jiong,qiong,xiong",
            "ou=ou,pou,mou,fou,dou,tou,nou,lou,gou,kou,hou,zhou,chou,shou,rou,zou,cou,sou,you,miu,diu,niu,liu,jiu,qiu,xiu",
            "e=e,me,de,te,ne,le,ge,ke,he,zhe,che,she,re,ze,ce,se",
            "en=en,ben,pen,men,fen,den,nen,gen,ken,hen,zhen,chen,shen,ren,zen,cen,sen,wen,dun,tun,lun,gun,kun,hun,zhun,chun,shun,run,zun,cun,sun",
            "eng=eng,beng,peng,meng,feng,deng,teng,neng,leng,geng,keng,heng,weng,zheng,cheng,sheng,reng,zeng,ceng,seng",
            "ei=ei,bei,pei,mei,fei,dei,tei,nei,lei,gei,kei,hei,zhei,shei,zei,wei,dui,tui,gui,kui,hui,zhui,chui,shui,rui,zui,cui,sui",
            "ie=ye,bie,pie,mie,die,tie,nie,lie,jie,qie,xie",
            "ue=yue,nue,lue,jue,que,xue",
            "u=u,bu,pu,mu,fu,du,tu,nu,lu,gu,ku,hu,zhu,chu,shu,ru,zu,cu,su,wu",
            "v=yu,nv,lv,ju,qu,xu",
            "vn=yun,jun,qun,xun",
            "i=i,bi,pi,mi,di,ti,ni,li,ji,qi,xi,yi",
            "in=yin,bin,pin,min,nin,lin,jin,qin,xin",
            "ing=ying,bing,ping,ming,ding,ting,ning,ling,jing,qing,xing",
            "ir=zhi,chi,shi,ri",
            "iz=zi,ci,si",
            "er=er",
            "ian=yan,bian,pian,mian,dian,tian,nian,lian,jian,qian,xian,yuan,juan,quan,xuan",
        }.SelectMany(line => line.Split('=')[1].Split(',').Select(s => (s, tail: line.Split('=')[0])))
         .ToDictionary(t => t.s, t => t.tail);

        /// <summary>
        /// CVV (十月式整音扩张) tail sample for a syllable, like OpenUtau's built-in ZH CVV phonemizer:
        /// "duang" → "_ang", sung at the end of a long note. Null if the syllable has no tail.
        /// Alternatives in order of preference (a voicebank may lack _un or _uai).
        /// </summary>
        public static string[] CvvTails(string syllable) {
            string consonant = Initial(syllable);
            string vowel = syllable[consonant.Length..];
            if ((vowel == "un" || vowel == "uan") && consonant is "j" or "q" or "x" or "y") {
                vowel = "v" + vowel[1..];
            }
            if (vowel == "an" && consonant == "y") {
                vowel = "ian";
            }
            if (!CvvTailOf.TryGetValue(vowel, out var tail)) {
                return System.Array.Empty<string>();
            }
            return tail switch {
                "_un" => new[] { "_un", "_en" },
                "_uai" => new[] { "_uai", "_ai" },
                _ => new[] { tail },
            };
        }

        /// <summary>Tails that close a syllable with n / ng (the only ones Japanese has, from ん).</summary>
        public static bool IsNasalTail(string tail) => tail.Contains('n');

        static readonly Dictionary<string, string> CvvTailOf =
            "ai=_ai,uai=_uai,an=_an,ian=_en2,uan=_an,van=_en2,ang=_ang,iang=_ang,uang=_ang,ao=_ao,iao=_ao,ou=_ou,iu=_ou,ong=_ong,iong=_iong,ei=_ei,ui=_ei,uei=_ei,en=_en,un=_un,uen=_un,eng=_eng,in=_in,ing=_ing,vn=_vn,er=_er"
            .Split(',').Select(p => p.Split('=')).ToDictionary(p => p[0], p => p[1]);
    }
}
