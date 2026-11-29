using Nuke.Playbook.Customisation.Art;

namespace _build;

internal class MyArt : ArtGallery
{
    public override string AsciiArt { get; } = @"
                                    _.-^^---....,,--       
                                _--                  --_  
                               <                        >)
                               |                         | 
                                \._                   _./  
                                   ```--. . , ; .--'''       
                                         | |   |             
                                      .-=||  | |=-.   
                                      `-=#$%&%$#=-'   
                                         | ;  :|     
                                _____.,-#%&$@%#&#~,._____";

    public override string ReleaseAsciiArt { get; } = @"       
                              \                           /
                               \                         /
                                \                       /
                                 ]                     [    ,'|
                                 ]                     [   /  |
                                 ]___               ___[ ,'   |
                                 ]  ]\             /[  [ |:   |
                                 ]  ] \           / [  [ |:   |
                                 ]  ]  ]         [  [  [ |:   |
                                 ]  ]  ]__     __[  [  [ |:   |
                                 ]  ]  ] ]\ _ /[ [  [  [ |:   |
                                 ]  ]  ] ] (#) [ [  [  [ :===='
                                 ]  ]  ]_].nHn.[_[  [  [
                                 ]  ]  ]  HHHHH. [  [  [
                                 ]  ] /   `HH(""N  \ [  [
                                 ]__]/     HHH  ""  \[__[
                                 ]         NNN         [
                                 ]         N/""         [
                                 ]         N H         [
                                /          N            \
                               /           q,            \
                              /                           \
                       ";
}
