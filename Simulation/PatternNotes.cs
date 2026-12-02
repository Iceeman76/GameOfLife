namespace GameOfLife.Simulation;

internal sealed record PatternNotes(string Description, string Article)
{
    private static readonly Dictionary<string, PatternNotes> Catalog = new(StringComparer.Ordinal)
    {
        ["Block"] = new("A square of four cells that stays put. Each cell has three live neighbors.", "Block"),
        ["Beehive"] = new("A six-cell still life with a hollow center. It often appears in the debris left by larger patterns.", "Beehive"),
        ["Loaf"] = new("John Conway found this seven-cell still life in 1969 while exploring what happens to five-cell shapes.", "Loaf"),
        ["Boat"] = new("A stable five-cell shape. Start with a tub and add one cell to an outer corner to make a boat.", "Boat"),
        ["Tub"] = new("Four cells form a stable diamond around an empty center. Each live cell has two live neighbors.", "Tub"),
        ["Eater 1"] = new("Bill Gosper’s seven-cell eater can absorb a correctly aimed glider and recover its original shape.", "Eater_1"),
        ["Blinker"] = new("Three cells alternate between a horizontal line and a vertical one every generation.", "Blinker"),
        ["Toad"] = new("Simon Norton found this six-cell oscillator in 1970. Its two offset rows return every other generation.", "Toad"),
        ["Beacon"] = new("John Conway’s two-phase oscillator has two diagonal blocks whose facing corners switch on and off.", "Beacon"),
        ["Pulsar"] = new("A symmetric oscillator with four synchronized quadrants. Its shape repeats every three generations.", "Pulsar"),
        ["Pentadecathlon"] = new("John Conway found this period-15 oscillator by following what happens to a straight row of ten cells.", "Pentadecathlon"),
        ["Queen bee shuttle"] = new("Bill Gosper’s oscillator bounces between two blocks every 30 generations. It forms the basis of his glider gun.", "Queen_bee_shuttle"),
        ["Glider"] = new("Richard Guy discovered this five-cell spaceship. It moves one cell diagonally every four generations.", "Glider"),
        ["Lightweight spaceship"] = new("John Conway’s nine-cell lightweight spaceship moves two cells in a straight line every four generations.", "Lightweight_spaceship"),
        ["Middleweight spaceship"] = new("An 11-cell spaceship that moves two cells in a straight line every four generations, at the same speed as the lightweight spaceship.", "Middleweight_spaceship"),
        ["Heavyweight spaceship"] = new("A 13-cell spaceship, the largest of the three classic weights. It moves two cells in a straight line every four generations.", "Heavyweight_spaceship"),
        ["Loafer"] = new("Josh Ball discovered this slow spaceship in 2013. It advances one cell in a straight line every seven generations.", "Loafer"),
        ["R-pentomino"] = new("John Conway studied this five-cell seed. Its active phase lasts 1,103 generations before leaving debris and escaping gliders.", "R-pentomino"),
        ["Diehard 130"] = new("Seven cells grow into a much larger reaction and then vanish completely on generation 130.", "Die_hard"),
        ["Acorn"] = new("Charles Corderman’s seven-cell seed takes 5,206 generations to settle, leaving a field of debris and escaping gliders.", "Acorn"),
        ["B-heptomino"] = new("This seven-cell seed becomes a Herschel plus a block after 20 generations, a useful transition in Life circuitry.", "B-heptomino"),
        ["Herschel"] = new("A seven-cell reaction used as a signal in Life circuitry. Specially arranged still lifes can guide it along a track.", "Herschel"),
        ["Edna"] = new("Erik de Neve found this 20 × 20 seed in 2010. Its activity takes 31,192 generations to settle.", "Edna"),
        ["Gosper glider gun"] = new("Bill Gosper built the first known glider gun in 1970. It launches a glider every 30 generations.", "Gosper_glider_gun"),
        ["Simkin glider gun"] = new("Michael Simkin found this compact glider gun in 2015. The mechanism repeats every 120 generations.", "Simkin_glider_gun"),
        ["Switch engine"] = new("Charles Corderman found this diagonal engine. It repeatedly moves through a cycle while leaving debris behind.", "Switch_engine"),
        ["Pufferfish"] = new("Richard Schank discovered this traveling pattern in 2014. It leaves pairs of stable blocks in its wake.", "Pufferfish"),
        ["Block-laying switch engine"] = new("Charles Corderman stabilized a switch engine so it could travel diagonally and leave an endless trail of blocks.", "Block-laying_switch_engine"),
        ["Primer"] = new("Dean Hickerson’s 1991 prime-number sieve uses gliders to filter a stream of spaceships, leaving signals that represent primes.", "Primer"),
        ["Gunstar"] = new("David Buckingham built this four-barreled glider gun in 1990. Its mechanism repeats every 144 generations.", "Gunstar"),
        ["Infinite glider hotel"] = new("David Bell’s 1992 construction moves its walls apart to make room for more gliders bouncing between them.", "Infinite_glider_hotel"),
        ["Infinite LWSS hotel"] = new("Jason Summers adapted the infinite glider hotel to accommodate a growing number of lightweight spaceships.", "Infinite_LWSS_hotel"),
        ["Turing machine"] = new("Paul Rendell built a Turing machine inside Life. Glider signals connect the machine’s rule table and its tape.", "Turing_machine"),
        ["Unit Life Cell"] = new("David Bell’s 1996 metacell represents one Life cell. A glider marks its state, which updates every 5,760 generations when tiled with its neighbors.", "P5760_unit_Life_cell"),
        ["OTCA metapixel"] = new("Brice Due’s 2006 metapixel starts on. Its bright center shows the state of a single simulated cell. Tiled metapixels can run Life at one step per 35,328 generations.", "OTCA_metapixel"),
        ["Breeder 1"] = new("Bill Gosper’s breeder leaves glider guns in its wake. Their output makes the population grow roughly with the square of time.", "Breeder_1"),
        ["3-engine Cordership gun"] = new("Paul Tooke’s gun repeatedly launches three-engine Corderships, a type of slow diagonal spaceship.", "3-engine_Cordership_gun"),
        ["Tethered rake"] = new("A switch engine moves at the tip of a growing arm. A stream of spaceships keeps the reaction on that moving tip going.", "Slide_gun#Tethered_rake"),
        ["Hacksaw"] = new("Dean Hickerson’s 1992 sawtooth grows and shrinks in cycles, with each successive peak much larger than the last.", "Hacksaw"),
        ["c/5 greyship"] = new("Hartmut Holzwart found this straight-traveling ship in 2010. On average, it advances one cell every five generations.", "C/5_orthogonal"),
        ["P94S"] = new("Dean Hickerson built this twelve-barreled glider gun around the AK47 reaction. Its cycle takes 94 generations.", "P94S"),
        ["log(t)^2 growth"] = new("Dean Hickerson built this slow-growing pattern in 1992. Its population grows roughly as the square of the logarithm of time.", "Log(t)%C2%B2_growth"),
        ["t log(t) growth"] = new("Dean Hickerson uses a series of glider guns in this 1990 construction to grow the population roughly as time times its logarithm.", "Tlog(t)_growth"),
        ["Achim's p144"] = new("Achim Flammenkamp found this oscillator in 1994. Its activity returns to the starting shape every 144 generations.", "Achim%27s_p144"),
        ["Kok's galaxy"] = new("Jan Kok discovered this oscillator in 1971. Its outer bars appear to rotate through an eight-generation cycle.", "Kok%27s_galaxy"),
        ["Copperhead"] = new("A Life researcher known as zdr discovered this spaceship in 2016. It advances one cell in a straight line every ten generations.", "Copperhead"),
        ["Sir Robin"] = new("Adam P. Goucher and Tomas Rokicki found this knightship in 2018. It moves two cells along one axis and one along the other every six generations.", "Sir_Robin"),
        ["Diehard 1413"] = new("Charity Engine found this asymmetric seed in 2023. It disappears completely after 1,413 generations.", "Die_hard#Natural_diehards"),
        ["Diehard 2500"] = new("Charity Engine found this symmetric seed in 2023. All its cells disappear on generation 2,500.", "Die_hard#Natural_diehards"),
        ["Diehard 50716"] = new("Pavel Grankovskiy designed this diehard, and Jiahao Yu made it more compact. A glider gun gradually clears a series of tubs before the last cells vanish on generation 50,716.", "Engineered_diehard"),
        ["Lidka"] = new("David Bell refined Andrzej Okrasinski’s discovery into this 13-cell seed, which takes 29,055 generations to settle.", "Lidka"),
        ["New gun 2"] = new("Bill Gosper’s gun makes blocks and uses a period-72 oscillator to turn them into gliders every 144 generations.", "New_gun_2")
    };

    public string SourceUrl => $"https://conwaylife.njohnston.ca/wiki/{Article}";

    public static PatternNotes? Find(string name) => Catalog.GetValueOrDefault(name);
}
