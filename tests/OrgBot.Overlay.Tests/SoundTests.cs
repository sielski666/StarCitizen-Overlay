using OrgBot.Overlay.Client;
using OrgBot.Overlay.ViewModels;

namespace OrgBot.Overlay.Tests;

public class SoundTests
{
    [Fact]
    public void The_chimes_are_real_wav_files_and_differ()
    {
        foreach (var wav in new[] { Chimes.Mention, Chimes.Bell })
        {
            Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(wav, 0, 4));
            Assert.Equal("WAVE", System.Text.Encoding.ASCII.GetString(wav, 8, 4));
            Assert.Equal(wav.Length - 8, BitConverter.ToInt32(wav, 4));
            Assert.Contains(wav.Skip(44), b => b != 0); // not silence
        }

        Assert.NotEqual(Chimes.Mention, Chimes.Bell);
    }

    [Fact]
    public void Mentions_and_bell_channels_each_have_their_own_sound_and_either_can_be_muted()
    {
        var mention = new Toast("a", "b", Important: true, Mention: true);
        var bell = new Toast("a", "b", Important: true);
        var settings = new OverlaySettings();
        Assert.Same(Chimes.Mention, MainViewModel.SoundFor(mention, settings));
        Assert.Same(Chimes.Bell, MainViewModel.SoundFor(bell, settings));
        Assert.Null(MainViewModel.SoundFor(new Toast("a", "b"), settings));

        settings.BellSound = false;
        Assert.Null(MainViewModel.SoundFor(bell, settings));
        Assert.NotNull(MainViewModel.SoundFor(mention, settings));

        settings.Sounds = false; // mute all
        Assert.Null(MainViewModel.SoundFor(mention, settings));
    }
}
